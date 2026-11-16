using System.ComponentModel;
using PlayKross.App.Localization;
using AppLanguage = PlayKross.App.Localization.Language;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using PlayKross.Contracts;
using PlayKross.Core.Settings;
using PlayKross.Windows.Presentation;
using PlayKross.Windows.Rooms;
namespace PlayKross.App;
public partial class MainWindow : Window
{
    private readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
    private MainWindowViewModel? model;
    private readonly PlayKross.Windows.Viewing.PlaybackAudioGate playbackAudioGate = new();
    private RoomHttpClient? roomClient;
    private string root = "";
    private Window? viewingWindow;
    private CancellationTokenSource? command;
    private bool closing, closed, synchronizingAudio;
    private readonly System.Windows.Threading.DispatcherTimer liveTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly System.Windows.Threading.DispatcherTimer copyFeedback = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly Stopwatch liveTime = new();
    public MainWindow()
    {
        InitializeComponent();
        Theme.WindowFrame.Apply(this);
        LanguagePicker.SelectedValue = AppLanguage.Current.Selected;
        UpdateLanguage();
        UpdateQualitySummary();
        liveTimer.Tick += (_, _) => ShowLiveTime();
        copyFeedback.Tick += (_, _) => { copyFeedback.Stop(); CopyButton.SetResourceReference(ContentProperty, "Text8"); };
        root = Environment.CurrentDirectory;
        if (!File.Exists(Path.Combine(root, "config/dependencies.json")))
        {
            for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
                if (File.Exists(Path.Combine(directory.FullName, "config/dependencies.json"))) { root = directory.FullName; break; }
        }
        roomClient = new(http); model = new(root, roomClient, playbackAudioGate); model.Nickname = AppLanguage.Text("Player"); DataContext = model;
        model.PropertyChanged += (_, args) => Dispatcher.InvokeAsync(() =>
        {
            if (args.PropertyName == nameof(model.CaptureLive)) { SetControls(); UpdateLiveTimer(); }
            if (args.PropertyName == nameof(model.Audio))
            {
                synchronizingAudio = true;
                try
                {
                    AudioModePicker.SelectedIndex = (int)model.Audio.Mode;
                    AudioSource.IsEnabled = model.Audio.Mode == AudioMode.Application;
                    AudioOutput.IsEnabled = model.Audio.Mode == AudioMode.SystemOutput;
                }
                finally { synchronizingAudio = false; }
            }
        });
    }
    private void LanguageChanged(object sender, SelectionChangedEventArgs args)
    {
        if (LanguagePicker?.SelectedValue is not string selected) return;
        AppLanguage.Current.Selected = selected;
        UpdateLanguage();
    }
    private void UpdateLanguage()
    {
        using var stream = typeof(MainWindow).Assembly.GetManifestResourceStream("PlayKross.StaticText.json")!;
        var texts = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
        foreach (var (key, text) in texts) Resources[key] = AppLanguage.Text(text);
        if (BitrateLabel is not null && Bitrate is not null) BitrateLabel.Text = AppLanguage.Text($"{Bitrate.Value:0.0} Mbps requested (megabits per second)");
        if (liveTime.IsRunning) ShowLiveTime();
        System.Windows.Markup.XmlLanguage locale = System.Windows.Markup.XmlLanguage.GetLanguage(AppLanguage.Current.Selected);
        SetValue(FrameworkElement.LanguageProperty, locale);
    }
    // The action bar counts up while this app is broadcasting. A restart begins a new count.
    private void UpdateLiveTimer()
    {
        if (model?.CaptureLive == true && !closing)
        {
            // CaptureLive is also re-announced while its value stays true.
            if (liveTime.IsRunning) return;
            liveTime.Restart(); ShowLiveTime();
            LiveTimerChip.Visibility = Visibility.Visible; liveTimer.Start();
        }
        else
        {
            liveTimer.Stop(); liveTime.Reset();
            LiveTimerChip.Visibility = Visibility.Collapsed;
        }
    }
    private void ShowLiveTime()
    {
        var elapsed = liveTime.Elapsed;
        var clock = elapsed.TotalHours >= 1 ? $"{(int)elapsed.TotalHours}:{elapsed.Minutes:00}:{elapsed.Seconds:00}" : $"{elapsed.Minutes}:{elapsed.Seconds:00}";
        LiveTimerText.Text = AppLanguage.Text($"Live for {clock}");
    }
    private void UpdateQualitySummary()
    {
        if (QualitySummary is null || Bitrate is null || Resolution?.SelectedItem is not ComboBoxItem resolution || Fps?.SelectedItem is not ComboBoxItem fps) return;
        QualitySummary.Text = $"{resolution.Tag}p · {fps.Tag} FPS · {Bitrate.Value:0.0} Mbps";
    }
    private void SetControls()
    {
        ConnectionControls.IsEnabled = command is null;
        Link.IsReadOnly = model?.CaptureLive == true;
        JoinButton.IsEnabled = model?.CaptureLive != true;
        SelectionControls.IsEnabled = command is null;
        CpuFallbackChoice.IsEnabled = model?.CaptureLive != true;
        SettingsControls.IsEnabled = command is null; StartButton.IsEnabled = command is null && model?.CaptureLive != true;
    }
    private async Task Run(Func<CancellationToken, Task> action)
    {
        if (command is not null || closing) return;
        using var cancellation = new CancellationTokenSource(); command = cancellation; SetControls();
        try { await action(cancellation.Token); }
        catch (OperationCanceledException) { }
        catch (Exception error) { MessageBox.Show(this, AppLanguage.Text(error.Message), "PlayKross", MessageBoxButton.OK, MessageBoxImage.Information); }
        finally { command = null; SetControls(); }
    }
    private async void JoinClick(object sender, RoutedEventArgs args) => await Run(model!.JoinAsync);
    private async void LeaveClick(object sender, RoutedEventArgs args) => await Run(async token => { viewingWindow?.Close(); await model!.LeaveAsync(token); });
    private async void RenameClick(object sender, RoutedEventArgs args) => await Run(model!.RenameAsync);
    private async void RefreshClick(object sender, RoutedEventArgs args) => await Run(model!.RefreshAsync);
    private async void ExportClick(object sender, RoutedEventArgs args) => await Run(async token =>
    {
        var report = await model!.ExportDiagnosticsAsync(token);
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = AppLanguage.Text("JSON report") + "|*.json", FileName = "playkross-diagnostics.json" };
        if (dialog.ShowDialog(this) == true) await File.WriteAllTextAsync(dialog.FileName, System.Text.Json.JsonSerializer.Serialize(report, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }), token);
    });
    private async void StartClick(object sender, RoutedEventArgs args) => await Run(token => { ReadSettings(); return model!.StartAsync(token); });
    private async void ApplyClick(object sender, RoutedEventArgs args) => await Run(token => { ReadSettings(); return model!.ApplySettingsAsync(token); });
    private async void StopClick(object sender, RoutedEventArgs args)
    {
        command?.Cancel();
        try { await model!.StopAsync(CancellationToken.None); }
        catch (Exception error) { MessageBox.Show(this, AppLanguage.Text(error.Message), "PlayKross"); }
    }
    private void ReadSettings()
    {
        var height = int.Parse(((ComboBoxItem)Resolution.SelectedItem).Tag.ToString()!);
        var fps = int.Parse(((ComboBoxItem)Fps.SelectedItem).Tag.ToString()!);
        model!.Settings = StreamSettings.DefaultFor(height, fps) with { BitrateMbps = (decimal)Bitrate.Value };
    }
    private void PresetChanged(object sender, SelectionChangedEventArgs args)
    {
        if (Bitrate is null || Resolution?.SelectedItem is not ComboBoxItem resolution || Fps?.SelectedItem is not ComboBoxItem fps) return;
        Bitrate.Value = (double)StreamSettings.DefaultFor(int.Parse(resolution.Tag.ToString()!), int.Parse(fps.Tag.ToString()!)).BitrateMbps;
        UpdateQualitySummary();
    }
    private void BitrateChanged(object sender, RoutedPropertyChangedEventArgs<double> args)
    {
        if (BitrateLabel is not null) BitrateLabel.Text = AppLanguage.Text($"{args.NewValue:0.0} Mbps requested (megabits per second)");
        UpdateQualitySummary();
    }
    private void AudioModeChanged(object sender, SelectionChangedEventArgs args)
    {
        if (synchronizingAudio || model is null || AudioSource is null || AudioOutput is null) return;
        var mode = (AudioMode)AudioModePicker.SelectedIndex;
        AudioSource.IsEnabled = mode == AudioMode.Application; AudioOutput.IsEnabled = mode == AudioMode.SystemOutput;
        model.Audio = mode switch
        {
            AudioMode.Application => new(AudioMode.Application, (AudioSource.SelectedItem as SourceDescriptor)?.Process),
            AudioMode.SystemOutput => new(AudioMode.SystemOutput, RenderEndpointId: (AudioOutput.SelectedItem as AudioOutputDescriptor)?.Id),
            _ => AudioSelection.Off
        };
    }
    private void AudioChanged(object sender, SelectionChangedEventArgs args)
    {
        if (model is not null && AudioModePicker.SelectedIndex == (int)AudioMode.Application && AudioSource.SelectedItem is SourceDescriptor source) model.SelectApplicationAudio(source);
    }
    private void CopyClick(object sender, RoutedEventArgs args)
    {
        if (model!.RoomLink.Length == 0) return;
        // Another program can hold the clipboard open; the button then simply shows no confirmation.
        try { Clipboard.SetText(model.RoomLink); }
        catch (System.Runtime.InteropServices.ExternalException) { return; }
        CopyButton.Content = AppLanguage.Text("Copied");
        copyFeedback.Stop(); copyFeedback.Start();
    }
    private void ViewClick(object sender, RoutedEventArgs args)
    {
        try { RoomHttpClient.ParseLink(model!.RoomLink); Process.Start(new ProcessStartInfo(model.RoomLink) { UseShellExecute = true }); }
        catch (Exception error) { MessageBox.Show(this, AppLanguage.Text(error.Message), "PlayKross"); }
    }
    private async void WatchClick(object sender, RoutedEventArgs args) => await Run(async token =>
    {
        var parsed = new Uri(model!.RoomLink); viewingWindow?.Close();
        var viewer = new Viewing.RoomWebView(root, roomClient!, playbackAudioGate);
        var window = Viewing.RoomViewerWindow.Create(viewer); window.Owner = this; viewingWindow = window;
        window.Closed += (_, _) => { viewer.Dispose(); if (viewingWindow == window) viewingWindow = null; };
        window.Show();
        try { await viewer.OpenRoomAsync(parsed, token); } catch { window.Close(); throw; }
    });
    private async void WindowClosing(object? sender, CancelEventArgs args)
    {
        if (closed) return; args.Cancel = true; if (closing) return; closing = true; command?.Cancel();
        liveTimer.Stop(); copyFeedback.Stop();
        try { viewingWindow?.Close(); await model!.DisposeAsync(); }
        finally { http.Dispose(); closed = true; _ = Dispatcher.BeginInvoke(new Action(Close)); }
    }
}
