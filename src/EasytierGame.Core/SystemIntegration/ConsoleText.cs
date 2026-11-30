using System.Runtime.InteropServices;
using System.Text;

namespace EasytierGame.Core.SystemIntegration;

/// <summary>
/// 外部命令输出的编码选择。
/// <para>
/// Windows 自带的命令行工具输出编码并不统一：实测 <c>netsh</c> 吐 UTF-8 字节，
/// 而 <c>schtasks</c> 吐 OEM 代码页（中文系统为 CP936/GBK）。
/// 不同系统/区域设置下同一命令也可能不同，因此做成可切换，由用户在增强工具里指定。
/// </para>
/// </summary>
public enum ConsoleEncodingMode
{
    /// <summary>先按严格 UTF-8 解，失败再按 GBK。适合不确定的环境。</summary>
    Auto = 0,

    /// <summary>强制 UTF-8。</summary>
    Utf8 = 1,

    /// <summary>强制 GBK(936) / 系统 OEM 代码页。</summary>
    Gbk = 2,
}

/// <summary>
/// 外部命令输出的编码转换。
/// <para>
/// .NET Core 默认不带 CP936 代码页表（<c>Encoding.GetEncoding(936)</c> 直接抛
/// NotSupportedException），这里用 Win32 转换，避免引入 CodePages 包。
/// </para>
/// </summary>
public static class ConsoleText
{
    /// <summary>当前编码模式。由增强工具页的开关设置。</summary>
    public static ConsoleEncodingMode Mode { get; set; } = ConsoleEncodingMode.Auto;

    /// <summary>把输出字节解码成文本。</summary>
    public static string Decode(byte[] bytes)
    {
        if (bytes.Length == 0)
        {
            return "";
        }

        // 有 BOM 就照 BOM 来，优先级高于用户选择
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        }

        switch (Mode)
        {
            case ConsoleEncodingMode.Utf8:
                return Encoding.UTF8.GetString(bytes);

            case ConsoleEncodingMode.Gbk:
                return DecodeLegacy(bytes);

            default:
                return DecodeAuto(bytes);
        }
    }

    /// <summary>
    /// 把 Latin1 透传进来的字符串还原成原始字节后解码。
    /// <para>
    /// 配合 <see cref="System.Diagnostics.ProcessStartInfo.StandardOutputEncoding"/>
    /// 设成 <see cref="Encoding.Latin1"/> 使用：Latin1 是 1:1 字节映射，
    /// 可以先无损拿到原始字节，再交给 <see cref="Decode(byte[])"/> 判定。
    /// </para>
    /// </summary>
    public static string Decode(string latin1Text)
    {
        if (string.IsNullOrEmpty(latin1Text))
        {
            return "";
        }

        return Decode(Encoding.Latin1.GetBytes(latin1Text));
    }

    /// <summary>
    /// 自动判定。注意局限：GBK 双字节序列偶然也构成合法 UTF-8 时会误判为 UTF-8，
    /// 这就是保留 <see cref="Mode"/> 手动开关的原因。
    /// </summary>
    private static string DecodeAuto(byte[] bytes)
    {
        // 纯 ASCII 无需判定（网卡名常常就是纯 ASCII）
        if (Array.TrueForAll(bytes, b => b < 0x80))
        {
            return Encoding.ASCII.GetString(bytes);
        }

        try
        {
            // 严格模式：非法 UTF-8 序列直接抛，而不是静默替换成 U+FFFD
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return DecodeLegacy(bytes);
        }
    }

    /// <summary>按 GBK / OEM / ANSI 代码页解码（中文系统为 CP936）。</summary>
    private static string DecodeLegacy(byte[] bytes)
    {
        foreach (var codePage in new[] { 936, GetOEMCP(), GetACP() })
        {
            try
            {
                var text = MultiByteToWideChar(codePage, bytes);
                if (!string.IsNullOrEmpty(text))
                {
                    return text;
                }
            }
            catch
            {
                // 换下一个代码页
            }
        }

        return Encoding.Latin1.GetString(bytes);
    }

    private static string MultiByteToWideChar(int codePage, byte[] bytes)
    {
        var count = NativeMultiByteToWideChar((uint)codePage, 0, bytes, bytes.Length, null, 0);
        if (count <= 0)
        {
            return "";
        }

        var buffer = new char[count];
        if (NativeMultiByteToWideChar((uint)codePage, 0, bytes, bytes.Length, buffer, count) <= 0)
        {
            return "";
        }

        return new string(buffer);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "MultiByteToWideChar")]
    private static extern int NativeMultiByteToWideChar(
        uint codePage, uint flags, byte[] multiByte, int multiByteLen, char[]? wideChar, int wideCharLen);

    [DllImport("kernel32.dll", EntryPoint = "GetOEMCP")]
    private static extern int GetOEMCP();

    [DllImport("kernel32.dll", EntryPoint = "GetACP")]
    private static extern int GetACP();
}
