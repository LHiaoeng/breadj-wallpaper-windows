using Lively.Common.Helpers;
using System;

Console.WriteLine($"Windows {Environment.OSVersion.Version}");
Check(TaskbarThemeUtil.IsSupported(new Version(10, 0, 22621, 1342)), "Earlier revision supports taskbar themes");
Check(!TaskbarThemeUtil.IsSupported(new Version(10, 0, 22621, 1343)), "First unsupported revision");
Check(!TaskbarThemeUtil.IsSupported(new Version(10, 0, 22621, 1344)), "Later revision");
Check(!TaskbarThemeUtil.IsSupported(new Version(10, 0, 26100, 0)), "Later build");
Console.WriteLine($"Current taskbar support: {TaskbarThemeUtil.IsSupportedOnCurrentSystem}");

static void Check(bool result, string scenario)
{
    if (!result)
        throw new InvalidOperationException(scenario);
    Console.WriteLine($"PASS {scenario}");
}
