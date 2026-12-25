using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using EasytierGame.Desktop.Controls;
using EasytierGame.Desktop.Services;
using EasytierGame.Desktop.ViewModels;

namespace EasytierGame.Desktop.Views;

/// <summary>
/// 主窗口。关闭按钮 = 隐藏到托盘（与 WPF 版一致），只有托盘“退出”才真正结束进程。
/// </summary>
public partial class MainWindow : Window
{
    private bool _reallyExit;
    private bool _exiting;
    private WindowManager? _windows;

    public MainWindow()
    {
        InitializeComponent();
        Opened += OnOpened;
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    /// <summary>子窗口管理器（主窗与托盘共用同一份）。</summary>
    public WindowManager Windows => _windows ??= new WindowManager(this, ViewModel!);

    private void OnOpened(object? sender, EventArgs e)
    {
        // 剪贴板需要 TopLevel
        ClipboardService.Attach(this);

        if (ViewModel is not null)
        {
            ViewModel.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName is nameof(MainViewModel.ConnectionTagKind)
                    or nameof(MainViewModel.ConnectionText))
                {
                    UpdateConnectionTag();
                }
            };

            ViewModel.RequestFocusHostname += (_, _) => FocusHostname();

            // 主题切换后状态标签的颜色要重取（刷子在 ThemeDictionaries 里）
            ActualThemeVariantChanged += (_, _) => UpdateConnectionTag();

            UpdateConnectionTag();
        }

        Services.ThemeManager.Apply(ViewModel?.State.Theme ?? false);
    }

    /// <summary>
    /// 状态标签配色：联机成功用实心绿底白字，其余用浅色底 + 强调色文字。
    /// </summary>
    private void UpdateConnectionTag()
    {
        if (ViewModel is null)
        {
            return;
        }

        var kind = ViewModel.ConnectionTagKind;

        // 主题刷子在 ThemeDictionaries 里，必须带当前变体查找，否则解析不到。
        // 用窗口自己的 ActualThemeVariant：静态开关在主题被外部改变时会过期。
        var variant = ActualThemeVariant;

        if (kind == "Success")
        {
            ConnectionTag.Background = Brush("SuccessBrush", Color.Parse("#15803D"), variant);
            ConnectionTagText.Foreground = Brushes.White;
            ConnectionTagText.FontWeight = FontWeight.SemiBold;
            return;
        }

        ConnectionTag.Background = Brush(kind + "LightBrush", Color.Parse("#F1F5F9"), variant);
        ConnectionTagText.Foreground = Brush(kind + "Brush", Color.Parse("#64748B"), variant);
        ConnectionTagText.FontWeight = FontWeight.Normal;
    }

    private static IBrush Brush(string key, Color fallback, ThemeVariant variant)
    {
        if (Application.Current?.TryFindResource(key, variant, out var res) == true && res is IBrush b)
        {
            return b;
        }

        return new SolidColorBrush(fallback);
    }

    /// <summary>把焦点移到“成员名”输入框并全选。</summary>
    private void FocusHostname()
    {
        Dispatcher.UIThread.Post(() =>
        {
            HostnameBox.Focus();
            HostnameBox.SelectAll();
        }, DispatcherPriority.Input);
    }

    /// <summary>由托盘“退出”调用。清理丢到后台，完成后 Shutdown。</summary>
    public void ExitApplication()
    {
        if (_exiting)
        {
            return;
        }

        _exiting = true;
        _reallyExit = true;

        _ = Task.Run(async () =>
        {
            try
            {
                if (ViewModel is not null)
                {
                    await ViewModel.PrepareExitAsync().WaitAsync(TimeSpan.FromSeconds(6));
                }
            }
            catch
            {
                // 清理失败也必须退出
            }
            finally
            {
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    (Application.Current?.ApplicationLifetime
                        as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.Shutdown();
                });
            }
        });

        Hide();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!_reallyExit)
        {
            // 按关闭按钮 = 收进托盘
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnClosing(e);
    }

    // ------------------------------------------------------------------
    // 服务器地址
    // ------------------------------------------------------------------

    private void OnServerUrlCommit(object? sender, string normalizedUrl)
    {
        if (ViewModel is null)
        {
            return;
        }

        var alreadyThere = ViewModel.BasePeers
            .Any(x => string.Equals(x, normalizedUrl, StringComparison.OrdinalIgnoreCase));

        var committed = ViewModel.CommitServerUrl(normalizedUrl);
        if (committed is null)
        {
            return;
        }

        ServerUrlBox.SetInput(committed);
        ViewModel.Services.Toast.Success(alreadyThere
            ? $"已选择服务器：{committed}"
            : $"已新增服务器：{committed}");
    }

    private void OnServerUrlEdit(object? sender, ServerUrlEdit edit)
    {
        if (ViewModel is null)
        {
            return;
        }

        var renamed = ViewModel.RenameServerUrl(edit.OldUrl, edit.NewUrl);
        ViewModel.SyncCollectionsFromState();

        if (renamed is null)
        {
            // 旧地址已不存在（比如刚被删掉）：回到当前节点
            ServerUrlBox.SetInput(ViewModel.SelectedServerUrl);
            return;
        }

        ServerUrlBox.SetInput(renamed);
        ViewModel.Services.Toast.Success($"已修改服务器：{renamed}");
    }

    private void OnServerUrlDelete(object? sender, string url)
    {
        if (ViewModel is null || string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        ViewModel.DeleteServerUrl(url);
        ViewModel.SyncCollectionsFromState();
        ServerUrlBox.SetInput(ViewModel.SelectedServerUrl);
        ViewModel.Services.Toast.Success($"已删除服务器：{url}");
    }

    private void OnServerUrlCopy(object? sender, string url)
    {
        if (ViewModel is null)
        {
            return;
        }

        ViewModel.CopyText(url, $"已复制：{url}");
    }

    // ------------------------------------------------------------------
    // 联机
    // ------------------------------------------------------------------

    private async void OnStartStop(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null)
        {
            return;
        }

        await ViewModel.ToggleConnectionCommand.ExecuteAsync(null);
    }

    private void OnOpenStartMenu(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null)
        {
            return;
        }

        Windows.ShowStartMenu(StartMenuButton);
    }

    private void OnShowLog(object? sender, RoutedEventArgs e) => Windows.ShowLog();

    private void OnShowMembers(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null)
        {
            return;
        }

        if (!ViewModel.IsStart)
        {
            ViewModel.Services.Toast.Warning("请先启动联机");
            return;
        }

        Windows.ShowMembers();
    }

    private void OnShowAdvance(object? sender, RoutedEventArgs e) => Windows.ShowAdvance();

    private void OnShowTool(object? sender, RoutedEventArgs e) => Windows.ShowTool();

    private void OnCoreManage(object? sender, RoutedEventArgs e) => Windows.ShowCoreManager();

    private void OnOpenShareMenu(object? sender, RoutedEventArgs e)
    {
        if (sender is Control anchor)
        {
            Windows.ShowShareMenu(anchor);
        }
    }

    private void OnToggleAutoStart(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not null)
        {
            _ = ViewModel.ToggleAutoStartAsync();
        }
    }

    private async void OnCopyIp(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not null)
        {
            await ViewModel.CopyIpAsync();
        }
    }

    private void OnEditIpv6(object? sender, RoutedEventArgs e) => Windows.ShowIpv6Editor();
}
