using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using EasytierGame.Core.Config;

namespace EasytierGame.Desktop.Controls;

/// <summary>一次“修改已保存节点”的请求（旧地址 → 新地址）。</summary>
public sealed record ServerUrlEdit(string OldUrl, string NewUrl);

/// <summary>
/// 服务器节点地址输入组件（增 / 删 / 改）。
/// <para>
/// 对外只暴露 <see cref="CommitRequested"/> / <see cref="EditRequested"/> /
/// <see cref="DeleteRequested"/> / <see cref="CopyRequested"/> 四个事件，校验集中在
/// <see cref="ServerUrlValidator"/>，不在窗口 code-behind 里散落校验逻辑。
/// </para>
/// </summary>
public partial class ServerUrlBox : UserControl
{
    /// <summary>已保存节点（列表显示用）。</summary>
    public static readonly StyledProperty<IEnumerable<string>?> CandidatesProperty =
        AvaloniaProperty.Register<ServerUrlBox, IEnumerable<string>?>(nameof(Candidates));

    /// <summary>当前节点地址（双向）。</summary>
    public static readonly StyledProperty<string> CurrentUrlProperty =
        AvaloniaProperty.Register<ServerUrlBox, string>(nameof(CurrentUrl), "");

    /// <summary>正在编辑的节点地址；null 表示新增模式。</summary>
    private string? _editingUrl;

    /// <summary>节点列表是否展开；默认收起以省空间。</summary>
    private bool _listExpanded;

    public ServerUrlBox()
    {
        InitializeComponent();
        ListPopup.PlacementTarget = ToggleButton;
        CandidateList.ItemsSource = Array.Empty<string>();
        UpdateListVisibility();
    }

    /// <summary>校验通过后的提交请求（参数为归一化地址）。</summary>
    public event EventHandler<string>? CommitRequested;

    /// <summary>修改已保存节点（参数为旧地址与新地址）。</summary>
    public event EventHandler<ServerUrlEdit>? EditRequested;

    /// <summary>列表项里的删除请求。</summary>
    public event EventHandler<string>? DeleteRequested;

    /// <summary>列表项里的复制请求。</summary>
    public event EventHandler<string>? CopyRequested;

    public IEnumerable<string>? Candidates
    {
        get => GetValue(CandidatesProperty);
        set => SetValue(CandidatesProperty, value);
    }

    public string CurrentUrl
    {
        get => GetValue(CurrentUrlProperty);
        set => SetValue(CurrentUrlProperty, value);
    }

    /// <summary>当前输入文本。</summary>
    private string InputText => UrlInput.Text ?? "";

    /// <summary>把输入框设为指定值。</summary>
    public void SetInput(string? url) => UrlInput.Text = url ?? "";

    /// <summary>清除错误提示（用于切换/显示已有地址时不报错）。</summary>
    private void ClearError() => SetError("");

    /// <summary>校验并提交（编辑模式下发出 <see cref="EditRequested"/>）。成功返回归一化地址。</summary>
    private string? Commit()
    {
        var result = ServerUrlValidator.Validate(InputText, out var normalized);
        if (!result.Ok)
        {
            SetError(result.Error ?? "地址无效");
            return null;
        }

        SetError("");

        if (_editingUrl is not null)
        {
            var oldUrl = _editingUrl;
            ExitEditMode();

            // 新旧相同：只是结束编辑，不发请求
            if (string.Equals(oldUrl, normalized, StringComparison.OrdinalIgnoreCase))
            {
                SetInput(CurrentUrl);
            }
            else
            {
                EditRequested?.Invoke(this, new ServerUrlEdit(oldUrl, normalized));
            }

            CollapseList();
            return normalized;
        }

        CommitRequested?.Invoke(this, normalized);
        CollapseList();
        return normalized;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == CandidatesProperty)
        {
            if (change.OldValue is INotifyCollectionChanged oldCollection)
            {
                oldCollection.CollectionChanged -= OnCandidatesChanged;
            }

            if (change.NewValue is INotifyCollectionChanged newCollection)
            {
                newCollection.CollectionChanged += OnCandidatesChanged;
            }

            CandidateList.ItemsSource = Candidates ?? Array.Empty<string>();
            UpdateListVisibility();
        }
        else if (change.Property == CurrentUrlProperty)
        {
            if (!string.IsNullOrEmpty(CurrentUrl) && UrlInput.Text != CurrentUrl)
            {
                SetInput(CurrentUrl);
            }
        }
    }

    private void OnCandidatesChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateListVisibility();

    private void UpdateListVisibility()
    {
        var count = Candidates?.Count() ?? 0;
        var hasAny = count > 0;
        ToggleButton.IsVisible = hasAny;
        EmptyHint.IsVisible = !hasAny;
        ToggleText.Text = $"已保存节点（{count}）{(_listExpanded ? " ▴" : " ▾")}";

        // 列表以下拉浮层弹出，不占界面高度
        var open = hasAny && _listExpanded;
        if (open)
        {
            ListHost.Width = Bounds.Width;
        }

        ListPopup.IsOpen = open;
    }

    // 点外部 / Esc 关掉浮层时同步状态
    private void OnListPopupClosed(object? sender, EventArgs e)
    {
        // 列表被整体清空再重填（同步状态）时也会关一次，那不算用户收起
        if (Candidates?.Any() == true)
        {
            _listExpanded = false;
        }

        UpdateListVisibility();
    }

    private void OnToggleListClick(object? sender, RoutedEventArgs e)
    {
        _listExpanded = !_listExpanded;
        UpdateListVisibility();
    }

    // 增/改/选完成后收起列表，把纵向空间腾给提示条
    private void CollapseList()
    {
        _listExpanded = false;
        UpdateListVisibility();
    }

    private void SetError(string text)
    {
        ErrorText.Text = text;
        ErrorRow.IsVisible = !string.IsNullOrEmpty(text);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        Commit();
        e.Handled = true;
    }

    private void OnSubmitClick(object? sender, RoutedEventArgs e) => Commit();

    private void OnCancelEditClick(object? sender, RoutedEventArgs e)
    {
        ExitEditMode();
        SetInput(CurrentUrl);
        ClearError();
    }

    private void OnItemUseClick(object? sender, RoutedEventArgs e)
    {
        if (!TryGetUrl(sender, out var url))
        {
            return;
        }

        ExitEditMode();
        CollapseList();

        // 不在这里校验：历史数据里可能有没带协议头的地址（如 public.easytier.top:11010），
        // 传过去直接作为当前节点；校验只在用户手动提交时进行。
        CommitRequested?.Invoke(this, url);
    }

    private void OnItemEditClick(object? sender, RoutedEventArgs e)
    {
        if (!TryGetUrl(sender, out var url))
        {
            return;
        }

        _editingUrl = url;
        SetInput(url);
        ClearError();
        SubmitButton.Content = "保存";
        CancelEditButton.IsVisible = true;
        CollapseList(); // 收起浮层，方便直接点「保存」
        UrlInput.Focus();
        UrlInput.SelectAll();
    }

    private void OnItemCopyClick(object? sender, RoutedEventArgs e)
    {
        if (TryGetUrl(sender, out var url))
        {
            CopyRequested?.Invoke(this, url);
        }
    }

    private void OnItemDeleteClick(object? sender, RoutedEventArgs e)
    {
        if (!TryGetUrl(sender, out var url))
        {
            return;
        }

        // 删掉的正好是正在编辑的节点：退出编辑，避免“保存”指向已不存在的旧地址
        if (string.Equals(_editingUrl, url, StringComparison.OrdinalIgnoreCase))
        {
            ExitEditMode();
        }

        DeleteRequested?.Invoke(this, url);
    }

    private void ExitEditMode()
    {
        _editingUrl = null;
        SubmitButton.Content = "添加";
        CancelEditButton.IsVisible = false;
    }

    private static bool TryGetUrl(object? sender, out string url)
    {
        url = (sender as Control)?.Tag as string ?? "";
        return !string.IsNullOrWhiteSpace(url);
    }
}
