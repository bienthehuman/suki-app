using BarcodeScanning;

namespace Warehouse.App.Views;

/// <summary>
/// The camera scanner (FLOWS.md › Screens › Scanner): full screen, returns the first code it reads. A light
/// switch for dim aisles, and Cancel (or the back button) to type the code instead.
/// </summary>
public sealed class ScannerPage : ContentPage
{
    private readonly TaskCompletionSource<string?> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CameraView _camera;
    private readonly Button _light;

    public ScannerPage()
    {
        Title = "Scan barcode";
        Shell.SetNavBarIsVisible(this, false);

        _camera = new CameraView
        {
            CameraFacing = CameraFacing.Back,
            CaptureQuality = CaptureQuality.Medium,
            BarcodeSymbologies = BarcodeFormats.All,
            ViewfinderMode = true, // only codes the worker can see in the preview
            TapToFocusEnabled = true,
            VibrationOnDetected = false, // IFeedback vibrates, once, with the right pattern
        };
        _camera.OnDetectionFinished += OnDetected;
        SemanticProperties.SetDescription(_camera, "Camera preview. Point it at the barcode.");

        _light = new Button { Text = "Light on" };
        _light.Clicked += (_, _) =>
        {
            _camera.TorchOn = !_camera.TorchOn;
            _light.Text = _camera.TorchOn ? "Light off" : "Light on";
        };

        var cancel = new Button { Text = "Type it instead" };
        cancel.Clicked += (_, _) => Finish(null);

        var hint = new Label { Text = "Point the camera at the barcode.", HorizontalTextAlignment = TextAlignment.Center };
        hint.SetDynamicResource(StyleProperty, "Body");

        var controls = new VerticalStackLayout
        {
            Spacing = 8,
            Padding = new Thickness(16),
            VerticalOptions = LayoutOptions.End,
            Children = { hint, new Grid { ColumnSpacing = 8, ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)], Children = { _light, cancel } } },
        };
        Grid.SetColumn(cancel, 1);
        controls.SetAppThemeColor(BackgroundColorProperty, Token("SurfaceLight"), Token("SurfaceDark"));

        Content = new Grid { Children = { _camera, controls } };
    }

    /// <summary>The first code read, or null when the worker cancelled.</summary>
    public Task<string?> Result => _result.Task;

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _camera.CameraEnabled = true;
    }

    protected override void OnDisappearing()
    {
        _camera.CameraEnabled = false;
        _camera.TorchOn = false;
        Finish(null);
        base.OnDisappearing();
    }

    protected override bool OnBackButtonPressed()
    {
        Finish(null);
        return true;
    }

    private void OnDetected(object? sender, OnDetectionFinishedEventArg e)
    {
        var code = e.BarcodeResults.Select(r => r.DisplayValue).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        if (code is not null)
        {
            _camera.PauseScanning = true;
            Finish(code);
        }
    }

    private static Color Token(string key) => (Color)Application.Current!.Resources[key];

    private void Finish(string? code)
    {
        if (_result.TrySetResult(code))
        {
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                if (Navigation.ModalStack.Contains(this))
                {
                    await Navigation.PopModalAsync(animated: false);
                }
            });
        }
    }
}
