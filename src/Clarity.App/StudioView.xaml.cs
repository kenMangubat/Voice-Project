using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Clarity.Core;
using Clarity.Speech;

namespace Clarity.App;

public partial class StudioView : UserControl
{
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(60) };
    private readonly ClarityPaths _paths = new();
    private Guid _session = Guid.NewGuid();
    private StudioStore? _store;
    private StudioAnalyzer? _analyzer;
    private StudioRecorder? _recorder;
    private CancellationTokenSource? _playing;
    private List<Take> _takes = [];
    private Take? _replace;
    private bool _settingPrompt, _checking;
    private int _skip, _generation;
    private record Choice(string Name);

    public StudioView()
    {
        InitializeComponent();
        LanguageChoice.ItemsSource = StudioGuide.Languages.Select(x => new Choice(x));
        Voice.ItemsSource = StudioGuide.Voices.Select(x => new Choice(x));
        _tick.Tick += Monitor;
    }

    private void OpenStudio(object sender, RoutedEventArgs e)
    {
        if (_checking) return;
        try
        {
            _store ??= new StudioStore(_paths);
            Refresh();
            SetPrompt(StudioGuide.Suggest(_takes));
            SelectPage(Guide);
            Idle();
        }
        catch (Exception ex)
        {
            ReportError(ex, "Couldn’t open your recordings. Check that you’re using the original Windows account.");
            Navigation.IsEnabled = Guide.IsEnabled = false;
        }
    }

    private void LeaveStudio(object sender, RoutedEventArgs e)
    {
        _generation++;
        _tick.Stop();
        _recorder?.Dispose();
        _recorder = null;
        _playing?.Cancel();
        _replace = null;
        if (!_checking) Release();
    }

    private void Release()
    {
        _analyzer?.Dispose();
        _analyzer = null;
        _store?.Dispose();
        _store = null;
    }

    private void Refresh()
    {
        _takes = _store!.List();
        var session = _takes.Where(t => t.Session == _session).ToArray();
        double minutes = session.Sum(t => t.Levels.Seconds) / 60;
        SessionSummary.Text = $"{session.Length} saved this session  ·  {minutes:F1} min" +
            (minutes >= 5 ? "  ·  Good time for a break." : "  ·  Aim for 5 min.");
        Goals.ItemsSource = StudioGuide.Goals(_takes);
        Coverage.Children.Clear();
        void Cell(string text, bool missing = false) => Coverage.Children.Add(new TextBlock
        {
            Text = text,
            Margin = new Thickness(0, 4, 0, 4),
            TextWrapping = TextWrapping.Wrap,
            Foreground = missing ? Brushes.Gold : Brushes.White
        });
        Cell("");
        foreach (string v in StudioGuide.Voices) Cell(v);
        foreach (string l in StudioGuide.Languages)
        {
            Cell(l);
            foreach (string v in StudioGuide.Voices)
            {
                int n = _takes.Count(t => t.Prompt.Language == l && t.Prompt.Voice == v);
                Cell(n == 0 ? "Needed" : n.ToString(), n == 0);
            }
        }
        Takes.ItemsSource = _takes;
        Takes.SelectedIndex = _takes.Count > 0 ? 0 : -1;
        UpdateLibrary();
    }

    private void SelectPage(StackPanel panel)
    {
        foreach (var (section, button) in new[] { (Guide, GuideButton), (Progress, ProgressButton), (Library, LibraryButton) })
        {
            section.Visibility = section == panel ? Visibility.Visible : Visibility.Collapsed;
            button.Background = section == panel ? new SolidColorBrush(Color.FromRgb(32, 81, 122)) : Brushes.Transparent;
        }
        Page.ScrollToTop();
        if (panel == Progress)
        {
            var suggestion = StudioGuide.Suggest(_takes);
            Notice.Text = $"{_takes.Count} saved  ·  {_takes.Sum(t => t.Levels.SpeechSeconds) / 60:F1} min of speech. Try {suggestion.Language} in your {suggestion.Voice.ToLowerInvariant()} voice next.";
        }
        else if (panel == Library)
        {
            Notice.Text = _takes.Count == 0 ? "No recordings yet. Choose Record to get started."
                : "Use headphones for playback. Other people may hear your speakers during calls.";
            UpdateLibrary();
        }
        else Notice.Text = _replace != null ? "Your old take stays saved until the replacement passes."
            : _takes.Count == 0 ? "Your first clear take becomes your voice reference. Speak alone in your normal voice."
            : "Read the line or edit it first. Pause half a second before and after speaking.";
    }

    private void NewSession(object sender, RoutedEventArgs e)
    {
        _session = Guid.NewGuid();
        SessionSummary.Text = "New session  ·  Aim for 5 min.";
        SuggestNext(sender, e);
    }

    private void ShowGuide(object sender, RoutedEventArgs e) => SelectPage(Guide);
    private void ShowProgress(object sender, RoutedEventArgs e) => SelectPage(Progress);
    private void ShowLibrary(object sender, RoutedEventArgs e) => SelectPage(Library);

    private void SuggestNext(object sender, RoutedEventArgs e)
    {
        _replace = null;
        SetPrompt(StudioGuide.Suggest(_takes));
        SelectPage(Guide);
        Idle();
    }

    private void SetPrompt(Reading prompt)
    {
        _settingPrompt = true;
        LanguageChoice.SelectedIndex = Array.IndexOf(StudioGuide.Languages, prompt.Language);
        Voice.SelectedIndex = Array.IndexOf(StudioGuide.Voices, prompt.Voice);
        Sentence.Text = prompt.Text;
        Cue.Text = prompt.Voice switch
        {
            "Quiet" => "Speak softly, as if someone nearby is sleeping.",
            "Loud" => "Project to the back of a room. Keep it comfortable and avoid shouting.",
            _ => "Use your everyday conversation voice."
        };
        _settingPrompt = false;
    }

    private void ChangePrompt(object sender, SelectionChangedEventArgs e)
    {
        if (_settingPrompt || _store == null) return;
        _skip = 0;
        UpdatePrompt();
    }
    private void Skip(object sender, RoutedEventArgs e) { _skip++; UpdatePrompt(); }
    private void UpdatePrompt()
    {
        if (LanguageChoice.SelectedItem is Choice l && Voice.SelectedItem is Choice v)
            SetPrompt(StudioGuide.Suggest(_takes, l.Name, v.Name, _skip));
    }

    private void Idle()
    {
        Navigation.IsEnabled = _replace == null;
        LanguageChoice.IsEnabled = Voice.IsEnabled = Record.IsEnabled = Guide.IsEnabled = true;
        SessionButton.IsEnabled = _replace == null;
        Sentence.IsReadOnly = false;
        Record.Content = _replace == null ? "●  Record" : "●  Record again";
        Record.Background = new SolidColorBrush(Color.FromRgb(20, 108, 165));
        Next.Visibility = _replace == null ? Visibility.Visible : Visibility.Collapsed;
        Discard.Visibility = _replace == null ? Visibility.Collapsed : Visibility.Visible;
        Level.Value = 0;
        Clock.Text = "0:00 / 0:30";
    }

    private async void ToggleRecording(object sender, RoutedEventArgs e)
    {
        if (_recorder != null) { await Finish(); return; }
        if (DataContext is not MainViewModel { SelectedInputDevice: { } device })
        {
            Notice.Text = "Choose a microphone under Devices first.";
            return;
        }
        if (string.IsNullOrWhiteSpace(Sentence.Text)) { Notice.Text = "Write a sentence to read first."; return; }
        try
        {
            _recorder = new StudioRecorder(device.Id);
            Navigation.IsEnabled = LanguageChoice.IsEnabled = Voice.IsEnabled = SessionButton.IsEnabled = false;
            Sentence.IsReadOnly = true;
            Next.Visibility = Visibility.Collapsed;
            Discard.Visibility = Visibility.Visible;
            Record.Content = "■  Stop and check";
            Record.Background = Brushes.Firebrick;
            Notice.Text = "Recording now. Pause briefly, read the line, then pause before you stop.";
            _tick.Start();
            Record.BringIntoView();
        }
        catch (Exception ex) { ReportError(ex, "Can’t use this mic. Check Windows microphone access, then refresh Devices."); }
    }

    private async void Monitor(object? sender, EventArgs args)
    {
        if (_recorder == null) return;
        double elapsed = _recorder.Seconds;
        Level.Value = Math.Clamp(100 + 35 * Math.Log10(Math.Max(.0001, _recorder.Peak)), 0, 100);
        Clock.Text = $"0:{(int)elapsed:00} / 0:30";
        if (elapsed >= 30 || _recorder.Ended) await Finish();
    }

    private void CancelRecording(object sender, RoutedEventArgs e)
    {
        _tick.Stop();
        _recorder?.Dispose();
        _recorder = null;
        _replace = null;
        Idle();
        Notice.Text = "Cancelled. Your saved recordings are unchanged.";
    }

    private async Task Finish()
    {
        _tick.Stop();
        var recorder = _recorder!;
        _recorder = null;
        int generation = _generation;
        _checking = true;
        Record.IsEnabled = false;
        Discard.Visibility = Visibility.Collapsed;
        Notice.Text = "Checking your recording…";
        Page.ScrollToTop();
        float[] audio = [];
        try
        {
            using (recorder) audio = await recorder.FinishAsync();
            if (generation != _generation) return;
            var prompt = new Reading(((Choice)LanguageChoice.SelectedItem).Name, ((Choice)Voice.SelectedItem).Name, Sentence.Text.Trim());
            var store = _store!;
            var reference = store.Enrollment();
            var result = await Task.Run(() => (_analyzer ??= new StudioAnalyzer(_paths)).Check(audio, reference));
            if (generation != _generation) return;
            if (!result.Accepted)
            {
                Notice.Text = "Try again. " + result.Problem;
                return;
            }
            store.Save(_session, prompt, result, audio, _replace?.Id);
            _replace = null;
            Refresh();
            _skip = 0;
            SetPrompt(StudioGuide.Suggest(_takes));
            SelectPage(Library);
            Notice.Text = result.Levels!.Snr < 20 ? "Saved. Try a quieter room to count toward your voice range."
                : "Saved. Listen below or choose Record for the next line.";
        }
        catch (Exception ex)
        {
            ReportError(ex, ex is InvalidDataException or FileNotFoundException or DllNotFoundException
                ? "The voice checker is missing or damaged. Restore the Studio models and libraries."
                : "Couldn’t finish this take. Check your mic and available disk space, then try again.");
        }
        finally
        {
            Array.Clear(audio);
            _checking = false;
            Idle();
            if (generation != _generation)
            {
                Release();
                if (IsLoaded) OpenStudio(this, new RoutedEventArgs());
            }
        }
    }
    private void ChooseTake(object sender, SelectionChangedEventArgs e) => UpdateLibrary();

    private void UpdateLibrary()
    {
        Waveform.Data = null;
        Play.IsEnabled = Redo.IsEnabled = Delete.IsEnabled = Takes.SelectedItem is Take;
        if (_store == null || Takes.SelectedItem is not Take take || Library.Visibility != Visibility.Visible) return;
        try
        {
            var bytes = _store.Playback(take.Id);
            try
            {
                var pcm = MemoryMarshal.Cast<byte, short>(bytes.AsSpan());
                var bars = new GeometryGroup();
                for (int k = 0; k < 100; k++)
                {
                    int peak = 0;
                    for (int j = k * pcm.Length / 100; j < (k + 1) * pcm.Length / 100; j++)
                        peak = Math.Max(peak, Math.Abs((int)pcm[j]));
                    double h = 1 + 24 * Math.Sqrt(peak / 32768d);
                    bars.Children.Add(new RectangleGeometry(new Rect(k * 4, 25 - h, 2.8, 2 * h), 1, 1));
                }
                bars.Freeze();
                Waveform.Data = bars;
            }
            finally { Array.Clear(bytes); }
        }
        catch (Exception ex) { ReportError(ex, "Couldn’t open this take. Check your Windows account."); }
    }

    private async void PlayTake(object sender, RoutedEventArgs e)
    {
        if (_playing != null) { _playing.Cancel(); return; }
        if (Takes.SelectedItem is not Take take || _store == null) return;
        using var token = new CancellationTokenSource();
        _playing = token;
        Navigation.IsEnabled = Takes.IsEnabled = Redo.IsEnabled = Delete.IsEnabled = false;
        Play.Content = "■  Stop";
        try { await StudioPlayer.PlayAsync(_store.Playback(take.Id), token.Token); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { ReportError(ex, "Playback failed. Select headphones or speakers as your Windows output."); }
        finally
        {
            Play.Content = "▶  Play";
            Navigation.IsEnabled = Takes.IsEnabled = Redo.IsEnabled = Delete.IsEnabled = true;
            _playing = null;
        }
    }

    private void RedoTake(object sender, RoutedEventArgs e)
    {
        if (Takes.SelectedItem is not Take take) return;
        _replace = take;
        SetPrompt(take.Prompt);
        SelectPage(Guide);
        Idle();
    }

    private void DeleteTake(object sender, RoutedEventArgs e)
    {
        if (Takes.SelectedItem is not Take take || _store == null) return;
        if (MessageBox.Show(Window.GetWindow(this), "Delete this recording and remove its progress? This can’t be undone.",
            "Delete recording", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            _store.Delete(take.Id);
            Refresh();
            SetPrompt(StudioGuide.Suggest(_takes));
            SelectPage(Library);
        }
        catch (Exception ex) { ReportError(ex, "Couldn’t delete the recording. Reopen Settings and try again."); }
    }

    private void ReportError(Exception ex, string message)
    {
        Notice.Text = message;
        Notice.ToolTip = ex.Message;
        Page.ScrollToTop();
    }
}

