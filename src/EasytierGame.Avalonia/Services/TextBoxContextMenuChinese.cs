using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;

namespace EasytierGame.Desktop.Services;

/// <summary>
/// 把输入框右键菜单改成中文，全局生效。
/// <para>
/// Avalonia 11 的 <see cref="TextBox"/> 内置 <see cref="MenuFlyout"/> 里，
/// 剪切/复制/粘贴三项的文本直接写在控件模板内部（<c>Header</c> 为空，也没有可覆盖的资源键），
/// 因此没法用样式改文字，只能在控件上换掉整个 <see cref="Control.ContextFlyout"/>。
/// </para>
/// <para>
/// 通过挂到 <c>Application.Styles</c> 的全局 <see cref="Style"/> 一次性作用于所有 TextBox；
/// 各菜单项直接调用 TextBox 自己的 <c>Cut/Copy/Paste/SelectAll</c>，行为与原内置菜单一致
/// （包括未选中文本时命令不可用的判断由这些方法内部处理）。
/// </para>
/// </summary>
public static class TextBoxContextMenuChinese
{
    /// <summary>建立全局样式，挂到 <c>Application.Styles</c>。</summary>
    /// <remarks>
    /// Setter 里的 flyout 是所有 TextBox 共用的同一个实例，
    /// 因此每个菜单项都通过 <c>MenuFlyout.Target</c> 现取被右键的那个控件，不能缓存控件。
    /// </remarks>
    public static Style Create()
    {
        var style = new Style(x => x.OfType<TextBox>());
        style.Setters.Add(new Setter(Control.ContextFlyoutProperty, BuildFlyout()));
        return style;
    }

    private static MenuFlyout BuildFlyout()
    {
        var flyout = new MenuFlyout();
        flyout.Items.Add(Item(flyout, "剪切", "Ctrl+X", tb => tb.Cut()));
        flyout.Items.Add(Item(flyout, "复制", "Ctrl+C", tb => tb.Copy()));
        flyout.Items.Add(Item(flyout, "粘贴", "Ctrl+V", tb => tb.Paste()));
        flyout.Items.Add(new Separator());
        flyout.Items.Add(Item(flyout, "全选", "Ctrl+A", tb => tb.SelectAll()));
        return flyout;
    }

    private static MenuItem Item(MenuFlyout flyout, string header, string gesture, Action<TextBox> action)
    {
        var item = new MenuItem
        {
            Header = header,
            InputGesture = KeyGesture.Parse(gesture),
        };

        item.Click += (_, _) =>
        {
            // MenuFlyout.Target 就是被右键的那个控件
            if (flyout.Target is TextBox tb)
            {
                action(tb);
            }
        };

        return item;
    }
}
