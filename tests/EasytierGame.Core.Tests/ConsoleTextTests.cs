using EasytierGame.Core.SystemIntegration;

namespace EasytierGame.Core.Tests;

/// <summary>
/// <see cref="ConsoleText"/> 的编码选择。
/// Windows 自带工具输出编码不统一：netsh 实测是 UTF-8，schtasks 是 OEM 代码页。
/// 这里锁住“自动 / 强制 UTF-8 / 强制 GBK”三种模式的行为。
/// </summary>
public class ConsoleTextTests : IDisposable
{
    public ConsoleTextTests()
    {
        OriginalMode = ConsoleText.Mode;
        ConsoleText.Mode = ConsoleEncodingMode.Auto;
    }

    private ConsoleEncodingMode OriginalMode { get; }

    public void Dispose() => ConsoleText.Mode = OriginalMode;

    private static byte[] GbkBytes(string text)
    {
        // .NET Core 不带 CP936 表，测试里用 Win32 转
        var chars = text.ToCharArray();
        var buffer = new byte[chars.Length * 2];
        var count = WideCharToMultiByte(936, 0, chars, chars.Length, buffer, buffer.Length, IntPtr.Zero, IntPtr.Zero);
        Assert.True(count > 0, "WideCharToMultiByte 失败");
        return buffer[..count];
    }

    [Fact]
    public void Auto_Utf8Bytes_ProducesChinese()
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes("以太网 3 蓝牙网络连接");

        Assert.Equal("以太网 3 蓝牙网络连接", ConsoleText.Decode(bytes));
    }

    [Fact]
    public void Auto_GbkBytes_ProducesChinese()
    {
        var bytes = GbkBytes("以太网 3 蓝牙网络连接");

        // 这串文本的 GBK 字节不是合法 UTF-8，自动模式会回落到 GBK
        Assert.Equal("以太网 3 蓝牙网络连接", ConsoleText.Decode(bytes));
    }

    [Fact]
    public void ForceUtf8_DecodesUtf8Bytes()
    {
        ConsoleText.Mode = ConsoleEncodingMode.Utf8;
        var bytes = System.Text.Encoding.UTF8.GetBytes("以太网 3");

        Assert.Equal("以太网 3", ConsoleText.Decode(bytes));
    }

    [Fact]
    public void ForceGbk_DecodesGbkBytes()
    {
        ConsoleText.Mode = ConsoleEncodingMode.Gbk;
        var bytes = GbkBytes("本地连接* 1");

        Assert.Equal("本地连接* 1", ConsoleText.Decode(bytes));
    }

    [Fact]
    public void ForceGbk_WinsOverAutoDetection()
    {
        // 同一份 GBK 字节：自动模式与强制 GBK 都必须给出正确中文
        var bytes = GbkBytes("蓝牙网络连接");

        var auto = ConsoleText.Decode(bytes);
        ConsoleText.Mode = ConsoleEncodingMode.Gbk;
        var forced = ConsoleText.Decode(bytes);

        Assert.Equal("蓝牙网络连接", auto);
        Assert.Equal("蓝牙网络连接", forced);
    }

    [Fact]
    public void Decode_AsciiBytes_PassesThrough_InEveryMode()
    {
        var bytes = System.Text.Encoding.ASCII.GetBytes("vEthernet (Default Switch)");

        foreach (var mode in Enum.GetValues<ConsoleEncodingMode>())
        {
            ConsoleText.Mode = mode;
            Assert.Equal("vEthernet (Default Switch)", ConsoleText.Decode(bytes));
        }
    }

    [Fact]
    public void Decode_EmptyBytes_ReturnsEmpty()
    {
        Assert.Equal("", ConsoleText.Decode(Array.Empty<byte>()));
    }

    [Fact]
    public void Decode_Utf8Bom_IsStripped_EvenInGbkMode()
    {
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }
            .Concat(System.Text.Encoding.UTF8.GetBytes("以太网"))
            .ToArray();

        ConsoleText.Mode = ConsoleEncodingMode.Gbk;

        Assert.Equal("以太网", ConsoleText.Decode(bytes));
    }

    [Fact]
    public void Decode_Latin1PassthroughString_MatchesByteOverload()
    {
        var bytes = GbkBytes("本地连接* 1");
        var latin1 = System.Text.Encoding.Latin1.GetString(bytes);

        Assert.Equal(ConsoleText.Decode(bytes), ConsoleText.Decode(latin1));
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, EntryPoint = "WideCharToMultiByte")]
    private static extern int WideCharToMultiByte(
        uint codePage, uint flags, char[] wideChar, int wideCharLen,
        byte[] multiByte, int multiByteLen, IntPtr defaultChar, IntPtr usedDefaultChar);
}
