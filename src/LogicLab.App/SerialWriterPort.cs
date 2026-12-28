using System.IO.Ports;
using LogicLab.Core.Electronics.Computer;

namespace LogicLab.App;

/// <summary>The USB serial port of a real Arduino.</summary>
internal sealed class SerialWriterPort : IWriterPort
{
    private readonly SerialPort port;

    /// <summary>Opens the port, which makes the Arduino start again.</summary>
    public SerialWriterPort(string name)
    {
        // Latin 1 takes any byte, so noise from a boot loader does no harm.
        port = new SerialPort(name, EepromProgrammer.BaudRate) { DtrEnable = true, RtsEnable = true, NewLine = "\n", WriteTimeout = 2000, Encoding = System.Text.Encoding.Latin1 };
        try
        {
            port.Open();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            port.Dispose();
            throw new EepromWriterException(ex is UnauthorizedAccessException
                ? $"{name} is in use by another program, such as the Arduino IDE's Serial Monitor. Close that first." + (OperatingSystem.IsLinux() ? " Or you may not use it: on most Linux systems you have to be in the group dialout." : "")
                : $"Could not open {name}: {ex.Message}");
        }
    }

    /// <summary>The ports of this computer, the numbers in their order.</summary>
    public static IReadOnlyList<string> Names()
    {
        try
        {
            return [.. SerialPort.GetPortNames().Distinct().OrderBy(n => n.Length).ThenBy(n => n, StringComparer.Ordinal)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException or System.ComponentModel.Win32Exception)
        {
            return [];
        }
    }

    public void Send(string line) => Guard(() =>
    {
        port.Write(line + "\n");
        return true;
    });

    public string? Receive(TimeSpan timeout) => Guard(() =>
    {
        port.ReadTimeout = (int)timeout.TotalMilliseconds;
        try
        {
            return port.ReadLine().TrimEnd('\r');
        }
        catch (TimeoutException)
        {
            return null;
        }
    });

    private static T Guard<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or TimeoutException)
        {
            throw new EepromWriterException("The connection to the Arduino was lost. Is it still plugged in?");
        }
    }

    public void Dispose()
    {
        try
        {
            port.Dispose();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Unplugged meanwhile.
        }
    }
}
