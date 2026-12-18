using System;
using System.IO;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using StepSignal;

internal static partial class Checks
{
    static void Press(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));

    static void Capture(MainWindow window, int width, int height, string label)
    {
        var root = window.Root;
        var size = new Size(width, height);
        root.Measure(size);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        root.Dispatcher.Invoke(DispatcherPriority.Render, new Action(() => { }));
        var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        image.Render(root);
        var file = new PngBitmapEncoder();
        file.Frames.Add(BitmapFrame.Create(image));
        using (var output = File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, label + ".png")))
            file.Save(output);
    }

    static partial void ViewTests()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var headphones = new Device("one", "Headphones (Realtek(R) Audio)", true);
        var speakers = new Device("two", "Speakers (Realtek(R) Audio)", false);
        var cable = new Device("three", "CABLE Input (VB-Audio Virtual Cable)", false);
        var window = new MainWindow(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ui-settings.txt"),
            new List<Device> { headphones, speakers });
        Capture(window, 1010, 708, "main");
        Check(window.OutputBox.SelectedItem == headphones && window.SourceBox.SelectedIndex == -1 &&
            window.TestButton.IsEnabled && window.Footsteps.IsChecked == true, "Safe first launch with preview enabled");
        Check(window.Body.ScrollableHeight == 0, "No standard-size scrolling");
        Press(window.StartButton);
        Check(window.Guide.Visibility == Visibility.Visible && !window.Body.IsEnabled, "Missing route opens guide");
        Capture(window, 1010, 708, "guide");
        Press(window.DoneButton);
        Check(window.Body.IsEnabled && window.Guide.Visibility == Visibility.Collapsed, "Guide returns to controls");
        window.SourceBox.SelectedItem = headphones;
        Check(!window.StartButton.IsEnabled && window.TestButton.IsEnabled, "Cannot start an audio loop");
        window.Volume.Value = 43;
        Press(window.WindCut);
        Check(window.Wind.Value == 91 && window.Volume.Value == 43, "Preset changes preserve output level");
        window.Steps.Value = 53;
        Check(window.PlotLabel.Text.Contains("CUSTOM"), "Manual tuning shown");
        window.Bypass.IsChecked = true;
        Press(window.Bypass);
        Check(window.PlotLabel.Text == "BYPASSED", "Bypass indicator");
        Capture(window, 805, 530, "compact");
        window.Body.ScrollToEnd();
        Capture(window, 805, 530, "compact-end");
        Check(window.Body.VerticalOffset > 0, "Short windows can scroll to the actions");
        window.Body.ScrollToTop();
        Press(window.ResetButton);
        Check(window.Volume.Value == 65 && window.Bypass.IsChecked == false, "Reset restores defaults");
        window.Refresh(new List<Device>());
        Capture(window, 895, 645, "unavailable");
        Check(window.Body.ScrollableHeight == 0, "Laptop layout fits at 895 by 645");
        Check(!window.TestButton.IsEnabled && !window.StartButton.IsEnabled, "No playback devices");
        window.Refresh(new List<Device> { headphones, cable });
        var firstCable = new MainWindow(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "no-prefs.txt"),
            new List<Device> { headphones, cable });
        Check(firstCable.SourceBox.SelectedItem == cable && firstCable.OutputBox.SelectedItem == headphones,
            "Recognized cable on first launch");
        firstCable.Close();
        window.SourceBox.SelectedItem = cable;
        window.OutputBox.SelectedItem = headphones;
        Capture(window, 944, 620, "laptop");
        window.Meter.Update(.08f, .03f);
        Capture(window, 1230, 813, "wide");
        Check(window.StartButton.IsEnabled && window.Body.ScrollableHeight == 0, "Refresh and route recovery");
        window.Close();
    }
}
