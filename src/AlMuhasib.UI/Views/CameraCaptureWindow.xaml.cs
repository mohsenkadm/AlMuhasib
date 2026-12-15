using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AForge.Video;
using AForge.Video.DirectShow;

namespace AlMuhasib.UI.Views;

public partial class CameraCaptureWindow : Window
{
    private readonly object _gate = new();
    private VideoCaptureDevice? _device;
    private Bitmap? _latest;
    private DateTime _lastFrame = DateTime.MinValue;

    public string? CapturedPath { get; private set; }

    public CameraCaptureWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => LoadDevices();
        Closed += (_, _) => StopCamera();
    }

    public static string? TryCapture(Window? owner)
    {
        var window = new CameraCaptureWindow
        {
            Owner = owner ?? Application.Current.MainWindow
        };
        return window.ShowDialog() == true ? window.CapturedPath : null;
    }

    private void LoadDevices()
    {
        try
        {
            var devices = new FilterInfoCollection(FilterCategory.VideoInputDevice);
            DeviceBox.Items.Clear();
            foreach (FilterInfo device in devices)
                DeviceBox.Items.Add(device);

            if (DeviceBox.Items.Count == 0)
            {
                EmptyText.Text = "لم يتم العثور على كاميرا. وصّل كاميرا الحاسوب أو برنامج كاميرا الهاتف، أو الصق الصورة من الحافظة.";
                return;
            }

            DeviceBox.SelectedIndex = 0;
        }
        catch (Exception ex)
        {
            EmptyText.Text = $"تعذر فتح الكاميرا: {ex.Message}";
        }
    }

    private void DeviceBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (DeviceBox.SelectedItem is not FilterInfo info)
            return;
        Start(info.MonikerString);
    }

    private void Start(string moniker)
    {
        StopCamera();
        _device = new VideoCaptureDevice(moniker);
        _device.NewFrame += OnNewFrame;
        _device.Start();
    }

    private void OnNewFrame(object sender, NewFrameEventArgs eventArgs)
    {
        var now = DateTime.UtcNow;
        if ((now - _lastFrame).TotalMilliseconds < 80)
            return;
        _lastFrame = now;

        using var frame = (Bitmap)eventArgs.Frame.Clone();
        var preview = ToBitmapSource(frame);
        lock (_gate)
        {
            _latest?.Dispose();
            _latest = (Bitmap)eventArgs.Frame.Clone();
        }

        Dispatcher.BeginInvoke(() =>
        {
            PreviewImage.Source = preview;
            EmptyText.Visibility = Visibility.Collapsed;
        });
    }

    private void Capture_Click(object sender, RoutedEventArgs e)
    {
        Bitmap? shot;
        lock (_gate)
            shot = _latest is null ? null : (Bitmap)_latest.Clone();

        if (shot is null)
        {
            Controls.BeautifulMessageDialog.ShowWarning("انتظر ظهور الصورة ثم أعد الالتقاط.");
            return;
        }

        try
        {
            var path = Path.Combine(Path.GetTempPath(), $"almuhasib-cam-{Guid.NewGuid():N}.jpg");
            shot.Save(path, ImageFormat.Jpeg);
            CapturedPath = path;
            DialogResult = true;
        }
        catch (Exception ex)
        {
            Controls.BeautifulMessageDialog.ShowError($"تعذر حفظ الصورة: {ex.Message}");
        }
        finally
        {
            shot.Dispose();
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void StopCamera()
    {
        if (_device is not null)
        {
            _device.NewFrame -= OnNewFrame;
            if (_device.IsRunning)
                _device.SignalToStop();
            _device = null;
        }

        lock (_gate)
        {
            _latest?.Dispose();
            _latest = null;
        }
    }

    private static BitmapSource ToBitmapSource(Bitmap bitmap)
    {
        var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            var length = Math.Abs(data.Stride) * bitmap.Height;
            var bytes = new byte[length];
            Marshal.Copy(data.Scan0, bytes, 0, length);
            var source = BitmapSource.Create(
                bitmap.Width,
                bitmap.Height,
                96,
                96,
                PixelFormats.Bgra32,
                null,
                bytes,
                data.Stride);
            source.Freeze();
            return source;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }
}
