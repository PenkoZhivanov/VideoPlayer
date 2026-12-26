using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using LibVLCSharp.Shared;

namespace VideoPlayer;

public partial class MainWindow : Window
{
    private readonly LibVLC _libVlc = new();
    private MediaPlayer? _player;
    private MediaPlayer Player => _player!;
    private Media? _media;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private bool _isSeeking;
    private bool _isFullscreen;
    private bool _hasFile;

    public MainWindow()
    {
        InitializeComponent();
        _player = new MediaPlayer(_libVlc);
        VideoView.MediaPlayer = _player;
        Player.Volume = (int)VolumeBar.Value;

        Player.Playing += (_, _) => Dispatcher.Invoke(() => SetPlayingState(true));
        Player.Paused += (_, _) => Dispatcher.Invoke(() => SetPlayingState(false));
        Player.Stopped += (_, _) => Dispatcher.Invoke(() => SetPlayingState(false));
        Player.EndReached += (_, _) => Dispatcher.Invoke(() => SetPlayingState(false));
        Player.LengthChanged += (_, e) => Dispatcher.Invoke(() =>
        {
            if (e.Length > 0) SeekBar.Maximum = e.Length / 1000.0;
        });
        Player.EncounteredError += (_, _) => Dispatcher.Invoke(() =>
            MessageBox.Show("LibVLC не можа да възпроизведе файла. Вижте дали кодекът се поддържа.",
                "Грешка при възпроизвеждане", MessageBoxButton.OK, MessageBoxImage.Warning));

        _timer.Tick += (_, _) => UpdateProgress();
        _timer.Start();
    }

    private void SetPlayingState(bool playing) =>
        PlayPauseButton.Content = playing ? "⏸ Пауза" : "▶ Пускане";

    private void OpenButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Отвори видео",
            Filter = "Видео файлове|*.mp4;*.mkv;*.avi;*.mov;*.wmv;*.webm;*.m4v;*.mpg;*.mpeg;*.ts;*.flv;*.3gp;*.ogv|Всички файлове|*.*"
        };
        if (dialog.ShowDialog() == true)
            LoadFile(dialog.FileName);
    }

    private void LoadFile(string path)
    {
        Player.Stop();
        _media?.Dispose();
        _media = new Media(_libVlc, path, FromType.FromPath);
        Player.Media = _media;
        Player.Volume = (int)VolumeBar.Value;
        Player.Play();
        _hasFile = true;
        HintText.Visibility = Visibility.Collapsed;
        PlayPauseButton.IsEnabled = StopButton.IsEnabled = true;
        Title = $"VideoPlayer — {System.IO.Path.GetFileName(path)}";
    }

    private void PlayPauseButton_Click(object sender, RoutedEventArgs e) => TogglePlay();

    private void TogglePlay()
    {
        if (!_hasFile) return;
        if (Player.IsPlaying)
        {
            Player.Pause();
        }
        else
        {
            if (Player.Length > 0 && Player.Time >= Player.Length)
                Player.Time = 0;
            Player.Play();
        }
    }

    private void StopButton_Click(object sender, RoutedEventArgs e)
    {
        Player.Stop();
        UpdateProgress();
    }

    private void UpdateProgress()
    {
        if (!_hasFile) return;
        if (!_isSeeking)
            SeekBar.Value = Math.Max(0, Player.Time / 1000.0);
        var total = Player.Length > 0 ? TimeSpan.FromMilliseconds(Player.Length) : TimeSpan.Zero;
        TimeText.Text = $"{Format(TimeSpan.FromMilliseconds(Math.Max(0, Player.Time)))} / {Format(total)}";
    }

    private static string Format(TimeSpan t) =>
        t.TotalHours >= 1 ? t.ToString(@"hh\:mm\:ss") : t.ToString(@"mm\:ss");

    // Click (or drag) anywhere on the track jumps to that point in the clip,
    // instead of the slider's default page-step behaviour.
    private void SeekBar_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isSeeking = true;
        SeekToPoint(e);
        e.Handled = true;
    }

    private void SeekBar_MouseMove(object sender, MouseEventArgs e)
    {
        if (_isSeeking && e.LeftButton == MouseButtonState.Pressed)
            SeekToPoint(e);
    }

    private void SeekBar_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_isSeeking)
        {
            SeekToPoint(e);
            _isSeeking = false;
        }
    }

    private void SeekToPoint(MouseEventArgs e)
    {
        if (!_hasFile || SeekBar.Maximum <= 0) return;

        var track = SeekBar.Template?.FindName("PART_Track", SeekBar) as FrameworkElement;
        double ratio = track is { ActualWidth: > 0 }
            ? Math.Clamp(e.GetPosition(track).X / track.ActualWidth, 0, 1)
            : Math.Clamp(e.GetPosition(SeekBar).X / SeekBar.ActualWidth, 0, 1);

        double seconds = ratio * SeekBar.Maximum;
        SeekBar.Value = seconds;
        Player.Time = (long)(seconds * 1000);
        UpdateProgress();
    }

    private void VolumeBar_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        // Fires during XAML loading, before the player is created in the constructor.
        if (_player is not null)
            _player.Volume = (int)e.NewValue;
    }

    private void Video_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) ToggleFullscreen();
        else if (_hasFile) TogglePlay();
    }

    private void FullscreenButton_Click(object sender, RoutedEventArgs e) => ToggleFullscreen();

    private void ToggleFullscreen()
    {
        _isFullscreen = !_isFullscreen;
        if (_isFullscreen) { WindowStyle = WindowStyle.None; WindowState = WindowState.Maximized; }
        else { WindowStyle = WindowStyle.SingleBorderWindow; WindowState = WindowState.Normal; }
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Space: TogglePlay(); e.Handled = true; break;
            case Key.Escape: if (_isFullscreen) ToggleFullscreen(); break;
            case Key.Left: SeekBy(-5000); break;
            case Key.Right: SeekBy(5000); break;
        }
    }

    private void SeekBy(long ms)
    {
        if (!_hasFile) return;
        Player.Time = Math.Clamp(Player.Time + ms, 0, Math.Max(0, Player.Length));
    }

    private void Window_DragOver(object sender, DragEventArgs e) =>
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
            LoadFile(files[0]);
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        _timer.Stop();
        Player.Dispose();
        _media?.Dispose();
        _libVlc.Dispose();
    }
}
