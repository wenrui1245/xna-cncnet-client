#nullable enable

using System;
using System.IO;
using DTAClient.Domain;
using Rampastring.Tools;
using Xunit;

namespace Client.Tests;

public sealed class YrGraphicsSettingsTests
{
    [Theory]
    [InlineData("gamemd_x64.exe", true)]
    [InlineData("Game/GAMEMD_X64.EXE", true)]
    [InlineData("gamemd.exe", false)]
    [InlineData("game.exe", false)]
    [InlineData("other_gamemd_x64.exe", false)]
    public void OnlyTheNativeEngineSkipsWrappers(string executable, bool expected)
        => Assert.Equal(expected, YrGraphicsSettings.IsNativeEngine(executable));

    [Fact]
    public void LegacyWrapperSelectionDoesNotOverrideNativeDefaults()
    {
        var ini = new IniFile();
        ini.SetStringValue("Compatibility", "Renderer", "CNC_DDRAW");

        Assert.Equal(YrRenderMode.Auto, YrGraphicsSettings.ReadRenderMode(ini));
        Assert.Equal(YrColorPrecision.Auto, YrGraphicsSettings.ReadColorPrecision(ini));
    }

    [Theory]
    [InlineData("cPu", "no", "CPU", "RGB565")]
    [InlineData("gpu", "Yes", "GPU", "RGB888")]
    [InlineData("Auto", "True", "Auto", "RGB888")]
    [InlineData("GPU", "FALSE", "GPU", "RGB565")]
    [InlineData("CPU", "0", "CPU", "RGB565")]
    [InlineData("CPU", "1", "CPU", "RGB888")]
    [InlineData("GPU.Low", "inherit", "Auto", "Auto")]
    [InlineData("Default", "Auto", "Auto", "Auto")]
    public void ReadsEngineValues(string renderer, string color, string expectedMode, string expectedPrecision)
    {
        var ini = new IniFile();
        ini.SetStringValue("Video", "Renderer", renderer);
        ini.SetStringValue("Video", "UseRGB888", color);

        Assert.Equal(expectedMode, YrGraphicsSettings.ReadRenderMode(ini).ToString());
        Assert.Equal(expectedPrecision, YrGraphicsSettings.ReadColorPrecision(ini).ToString());
    }

    [Fact]
    public void AllCombinationsSurviveSavingAndReopeningTheSameFile()
    {
        string path = Path.GetTempFileName();
        try
        {
            var ini = new IniFile(path);
            ini.SetStringValue("Video", "ScreenWidth", "1920");
            ini.SetStringValue("Video", "UseRGB888", "yes");

            foreach (var mode in Enum.GetValues<YrRenderMode>())
            {
                foreach (var precision in Enum.GetValues<YrColorPrecision>())
                {
                    YrGraphicsSettings.Save(ini, mode, precision);
                    ini.WriteIniFile();
                    ini = new IniFile(path);

                    Assert.Equal(mode.ToString(), ini.GetStringValue("Video", "Renderer", null));
                    string? expected = precision switch
                    {
                        YrColorPrecision.RGB565 => "no",
                        YrColorPrecision.RGB888 => "yes",
                        _ => null
                    };

                    Assert.Equal(expected, ini.GetStringValue("Video", "UseRGB888", null));
                    Assert.Equal(mode, YrGraphicsSettings.ReadRenderMode(ini));
                    Assert.Equal(precision, YrGraphicsSettings.ReadColorPrecision(ini));
                    Assert.Equal("1920", ini.GetStringValue("Video", "ScreenWidth", null));
                    Assert.Null(ini.GetStringValue("Debug", "MaxSimdLevel", null));
                    Assert.Null(ini.GetStringValue("Compatibility", "Renderer", null));
                }
            }
        }
        finally
        {
            File.Delete(path);
        }
    }
}
