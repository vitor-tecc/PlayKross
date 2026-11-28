using PlayKross.Contracts;
using PlayKross.Core.Capture;
using Xunit;
namespace PlayKross.Core.Tests;

public sealed class AudioPolicyTests
{
    private static readonly ProcessIdentity Original = new(42, 1000, "C:\\Games\\game.exe");
    private static readonly SourceDescriptor Window = new("window:1:42:1000", SourceKind.Window, 1, Original, "Game 🎮");
    [Theory]
    [InlineData(ProcessClassification.OwnProcessTree)]
    [InlineData(ProcessClassification.Unknown)]
    public void OwnPlaybackAndUnknownSourcesRemainIneligible(ProcessClassification classification)
    {
        var result = AudioPolicy.Evaluate(Window, classification);
        Assert.False(result.Allowed);
        Assert.NotEmpty(result.Reason);
    }
    [Theory]
    [InlineData(ProcessClassification.Browser)]
    [InlineData(ProcessClassification.SharedHost)]
    public void SharedProcessesCanBeExplicitlySelectedWithoutTabIsolation(ProcessClassification classification)
    {
        var result = AudioPolicy.Evaluate(Window, classification);
        Assert.True(result.Allowed);
        Assert.Contains("child", result.Reason);
        Assert.Contains("tabs", result.Reason);
    }
    [Fact]
    public void DiscordCanBeSelectedAndItsCallAudioIsDisclosed()
    {
        var result = AudioPolicy.Evaluate(Window, ProcessClassification.Discord);
        Assert.True(result.Allowed); Assert.Contains("voices", result.Reason);
    }
    [Fact]
    public void ExplicitKnownApplicationCanUseExperimentalTreeAudio()
    {
        var result = AudioPolicy.Evaluate(Window, ProcessClassification.VerifiedApplication);
        Assert.True(result.Allowed); Assert.Contains("child", result.Reason);
    }
    [Fact]
    public void MonitorSelectionDoesNotEnableAudio() => Assert.False(AudioPolicy.Evaluate(new("monitor:1", SourceKind.Monitor, 1, null, "Display"), ProcessClassification.VerifiedApplication).Allowed);
    [Fact]
    public void DeniedProcessInspectionIsNotEligible() => Assert.False(AudioPolicy.Evaluate(Window with { Process = null }, ProcessClassification.VerifiedApplication).Allowed);
    [Theory]
    [InlineData("C:/Steam/steamapps/common/Geometry Dash/GeometryDash.exe", true)]
    [InlineData("C:/Other/GeometryDash.exe", true)]
    [InlineData("C:/Discord.exe", true)]
    [InlineData("C:/msedgewebview2.exe", true)]
    [InlineData("C:/PlayKross.exe", false)]
    [InlineData("C:/Game.exe", true)]
    public void SupportedAudioProfileIsIndependentOfUi(string image, bool allowed) =>
        Assert.Equal(allowed, AudioPolicy.EvaluateApplication(Original with { ExecutablePath = image }).Allowed);

    public static TheoryData<AudioSelection> ContradictorySelections => new()
    {
        new(AudioMode.Off, Original),
        new(AudioMode.Off, RenderEndpointId: "speakers"),
        new(AudioMode.Application),
        new(AudioMode.Application, Original with { Pid = 0 }),
        new(AudioMode.Application, Original with { CreationFileTime = 0 }),
        new(AudioMode.Application, Original with { ExecutablePath = "" }),
        new(AudioMode.Application, Original with { ExecutablePath = "   " }),
        new(AudioMode.Application, Original, "speakers"),
        new(AudioMode.SystemOutput),
        new(AudioMode.SystemOutput, RenderEndpointId: ""),
        new(AudioMode.SystemOutput, RenderEndpointId: "   "),
        new(AudioMode.SystemOutput, RenderEndpointId: "default"),
        new(AudioMode.SystemOutput, RenderEndpointId: " DEFAULT "),
        new(AudioMode.SystemOutput, Original, "speakers"),
        new((AudioMode)999)
    };

    [Theory]
    [MemberData(nameof(ContradictorySelections))]
    public void SelectionRejectsContradictoryFields(AudioSelection audio)
    {
        var result = AudioPolicy.EvaluateSelection(audio, SourceKind.Monitor);
        Assert.False(result.Allowed);
        Assert.NotEmpty(result.Reason);
    }

    [Theory]
    [InlineData(SourceKind.Monitor)]
    [InlineData(SourceKind.Window)]
    public void SystemOutputWorksWithAnyVideoAndDisclosesMixedSound(SourceKind videoKind)
    {
        var result = AudioPolicy.EvaluateSelection(new(AudioMode.SystemOutput, RenderEndpointId: "{render-speakers}"), videoKind);
        Assert.True(result.Allowed);
        Assert.Contains("Discord", result.Reason);
        Assert.Contains("playback", result.Reason);
    }

    [Theory]
    [InlineData(SourceKind.Window)]
    [InlineData(SourceKind.Monitor)]
    public void StandaloneAppIsEligible(SourceKind videoKind)
    {
        var result = AudioPolicy.EvaluateSelection(new(AudioMode.Application, Original), videoKind);
        Assert.True(result.Allowed);
        Assert.Contains("child", result.Reason);
    }

    [Theory]
    [InlineData("C:/Apps/PlayKross.exe")]
    [InlineData("C:/Apps/PlayKross.App.exe")]
    [InlineData("C:/Apps/obs64.exe")]
    public void OwnPlaybackRemainsIneligible(string image) =>
        Assert.False(AudioPolicy.EvaluateSelection(new(AudioMode.Application, Original with { ExecutablePath = image }), SourceKind.Window).Allowed);

    [Theory]
    [InlineData("C:/Apps/chrome.exe")]
    [InlineData("C:/Apps/DISCORDcanary.exe")]
    [InlineData("C:\\Apps\\MSEDGE.exe")]
    [InlineData("C:/Apps/msedgewebview2.exe")]
    [InlineData("C:/Apps/firefox.exe")]
    [InlineData("C:/Apps/brave.exe")]
    [InlineData("C:/Apps/opera.exe")]
    [InlineData("C:/Apps/chromium.exe")]
    [InlineData("C:/Apps/steamwebhelper.exe")]
    [InlineData("C:/Windows/explorer.exe")]
    [InlineData("C:/Windows/rundll32.exe")]
    [InlineData("C:/Windows/dllhost.exe")]
    public void BrowsersSharedHostsAndDiscordCanBeSelectedForApplicationAudio(string image) =>
        Assert.True(AudioPolicy.EvaluateSelection(new(AudioMode.Application, Original with { ExecutablePath = image }), SourceKind.Window).Allowed);

    [Fact]
    public void OwnerCannotSelectItselfUnderAnUnrecognizedImageName() =>
        Assert.False(AudioPolicy.EvaluateSelection(new(AudioMode.Application, Original), SourceKind.Window, Original.Pid).Allowed);

    [Fact]
    public void ExplicitModesDoNotImplicitlySelectSystemAudio()
    {
        Assert.True(AudioPolicy.EvaluateSelection(AudioSelection.Off, SourceKind.Monitor).Allowed);
        Assert.Equal(AudioMode.Off, AudioSelection.Off.Mode);
        Assert.Equal(AudioMode.Application, new AudioSelection(AudioMode.Application, Original).Mode);
        Assert.Null(new AudioSelection(AudioMode.Application, Original).RenderEndpointId);
    }
    [Fact]
    public void ClosedOrReusedProcessIsNotSameSelection()
    {
        Assert.False(AudioPolicy.IsSameProcess(Original, null));
        Assert.False(AudioPolicy.IsSameProcess(Original, Original with { CreationFileTime = 1001 }));
        Assert.False(AudioPolicy.IsSameProcess(Original, Original with { ExecutablePath = "C:\\Apps\\Discord.exe" }));
        Assert.True(AudioPolicy.IsSameProcess(Original, Original with { ExecutablePath = "c:\\games\\GAME.exe" }));
    }
}
