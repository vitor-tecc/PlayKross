using PlayKross.Contracts;
namespace PlayKross.Core.Capture;

public enum ProcessClassification { VerifiedApplication, Discord, Browser, SharedHost, OwnProcessTree, Unknown }
public sealed record AudioEligibility(bool Allowed, string Reason);
public static class AudioPolicy
{
    public static AudioEligibility EvaluateSelection(AudioSelection audio, SourceKind videoKind, int ownerPid = 0)
    {
        switch (audio.Mode)
        {
            case AudioMode.Off:
                return audio.Application is null && audio.RenderEndpointId is null
                    ? new(true, "Audio is off.")
                    : new(false, "Audio off cannot include an application or output device.");
            case AudioMode.Application:
                return audio.RenderEndpointId is null
                    ? EvaluateApplication(audio.Application, ownerPid)
                    : new(false, "Application audio cannot include an output device.");
            case AudioMode.SystemOutput:
                if (audio.Application is not null || string.IsNullOrWhiteSpace(audio.RenderEndpointId) ||
                    string.Equals(audio.RenderEndpointId.Trim(), "default", StringComparison.OrdinalIgnoreCase))
                    return new(false, "Select a concrete output device for system audio, without an application.");
                // The owner accepts that the mixed output can include sound from other apps,
                // whichever video source is shared.
                return new(true, videoKind == SourceKind.Monitor
                    ? "Captures this output's mixed sound, including Discord and incoming room playback. Avoid feedback."
                    : "Captures this output's mixed sound, not only the shared window: other apps, Discord and incoming room playback are included. Avoid feedback.");
            default:
                return new(false, "Unknown audio mode.");
        }
    }

    public static AudioEligibility Evaluate(SourceDescriptor source, ProcessClassification classification)
    {
        if (source.Process is not { Pid: > 0, CreationFileTime: > 0 } || string.IsNullOrWhiteSpace(source.Process.ExecutablePath))
            return new(false, "Select a running application with an exact process identity for audio; a display does not select audio.");
        return classification == ProcessClassification.Discord
            ? new(true, "Captures Discord and its child processes, including other people's voices in calls. Avoid feedback.")
            : classification is ProcessClassification.Browser or ProcessClassification.SharedHost
            ? new(true, "Captures this app and its child processes, potentially including other tabs, web Discord and room playback. Individual tabs are not isolated; avoid feedback.")
            : classification == ProcessClassification.VerifiedApplication
            ? new(true, "Experimental: captures this app and its child processes. Future children cannot be guaranteed excluded; keep Discord and room playback outside this app's process tree.")
            : new(false, classification switch
            {
                ProcessClassification.OwnProcessTree => "Room playback cannot be captured; this prevents feedback.",
                _ => "This application's audio isolation has not been verified. Video remains available."
            });
    }

    public static AudioEligibility EvaluateApplication(ProcessIdentity? process, int ownerPid = 0)
    {
        var image = process?.ExecutablePath?.Replace('/', '\\') ?? "";
        var name = image[(image.LastIndexOf('\\') + 1)..].ToLowerInvariant();
        // Match the independent native AllowsApplicationAudioImage exclusions; eligibility alone does
        // not establish liveness, owner-tree membership or child-process isolation.
        var classification = name switch
        {
            _ when name.Contains("discord", StringComparison.Ordinal) => ProcessClassification.Discord,
            _ when name.Contains("playkross", StringComparison.Ordinal) || name.Contains("playkross", StringComparison.Ordinal) => ProcessClassification.OwnProcessTree,
            "obs64.exe" => ProcessClassification.OwnProcessTree,
            "chrome.exe" or "msedge.exe" or "msedgewebview2.exe" or "firefox.exe" or "brave.exe" or "opera.exe" or "chromium.exe" => ProcessClassification.Browser,
            "steamwebhelper.exe" or "explorer.exe" or "rundll32.exe" or "dllhost.exe" => ProcessClassification.SharedHost,
            _ => ProcessClassification.VerifiedApplication
        };
        if (process is not null && ownerPid > 0 && process.Pid == ownerPid) classification = ProcessClassification.OwnProcessTree;
        return Evaluate(new("audio", SourceKind.Window, 0, process, "Selected application"), classification);
    }

    public static bool IsSameProcess(ProcessIdentity? selected, ProcessIdentity? current) =>
        selected is { Pid: > 0, CreationFileTime: > 0 } && current is not null &&
        selected.Pid == current.Pid && selected.CreationFileTime == current.CreationFileTime &&
        !string.IsNullOrEmpty(selected.ExecutablePath) &&
        string.Equals(selected.ExecutablePath, current.ExecutablePath, StringComparison.OrdinalIgnoreCase);
}
