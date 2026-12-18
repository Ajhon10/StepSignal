using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace StepSignal
{
    public partial class MainWindow : Window
    {
        readonly Preferences preferences;
        readonly string settingsFile;
        readonly DispatcherTimer pulse = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(55) };
        readonly DispatcherTimer saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        Engine engine;
        bool updating = true, closing;
        int plotRate = 48000;
        IInputElement previousFocus;
        Device SourceDevice => SourceBox.SelectedItem as Device;
        Device OutputDevice => OutputBox.SelectedItem as Device;
        Brush ColorOf(string key) => (Brush)FindResource(key);

        void FitWindow(object sender, SizeChangedEventArgs e)
        {
            bool compact = e.NewSize.Height < 680;
            ConsolePanel.Margin = compact ? new Thickness(14, 10, 14, 10) : new Thickness(22, 20, 22, 16);
            PlotPanel.Margin = compact ? new Thickness(0, 8, 0, 8) : new Thickness(0, 17, 0, 16);
            PlotRow.MinHeight = compact ? 132 : 164;
            ProfilePanel.Padding = RoutePanel.Padding = compact ? new Thickness(17, 10, 17, 10) : new Thickness(22, 18, 22, 20);
            SourceTitle.Margin = OutputTitle.Margin = compact ? new Thickness(0, 6, 0, 4) : new Thickness(0, 15, 0, 7);
            SourceBox.Height = OutputBox.Height = compact ? 36 : 42;
            LevelDivider.Margin = new Thickness(0, 0, 0, compact ? 8 : 16);
            TestButton.Margin = compact ? new Thickness(0, 8, 0, 6) : new Thickness(0, 20, 0, 10);
        }

        public MainWindow() : this(Preferences.Location, null) { }

        internal MainWindow(string file, List<Device> fixture)
        {
            InitializeComponent();
            settingsFile = file;
            preferences = Preferences.Read(file);
            SetMix(preferences.Sound);
            Refresh(fixture);
            pulse.Tick += Tick;
            saveTimer.Tick += (s, e) => Save();
            Closed += (s, e) =>
            {
                closing = true;
                pulse.Stop();
                engine?.Dispose();
                if (saveTimer.IsEnabled) Save();
            };
            Height = Math.Min(Height, SystemParameters.WorkArea.Height - 12);
            Width = Math.Min(Width, SystemParameters.WorkArea.Width - 12);
        }

        void Save()
        {
            saveTimer.Stop();
            if (!preferences.Save(settingsFile) && !closing)
                SetStatus("SAVE ERROR", "Could not save settings. Changes still apply until the app closes.", "Warning");
        }

        void Dirty()
        {
            saveTimer.Stop();
            saveTimer.Start();
        }

        void SetMix(Mix mix)
        {
            updating = true;
            Steps.Value = mix.Steps; Wind.Value = mix.Wind;
            Peaks.Value = mix.Peaks; Volume.Value = mix.Volume;
            Bypass.IsChecked = mix.Bypass;
            updating = false;
            SyncMix();
        }

        void PickProfile(object sender, RoutedEventArgs e)
        {
            var selected = Mix.Presets[int.Parse((string)((RadioButton)sender).Tag)];
            SetMix(new Mix(selected.Steps, selected.Wind, selected.Peaks, (int)Volume.Value));
        }

        void Reset(object sender, RoutedEventArgs e) => SetMix(Mix.Presets[1]);
        void ChangeMix(object sender, RoutedPropertyChangedEventArgs<double> e) { if (!updating) SyncMix(); }
        void ChangeBypass(object sender, RoutedEventArgs e) => SyncMix();

        void SyncMix()
        {
            var mix = new Mix((int)Steps.Value, (int)Wind.Value, (int)Peaks.Value, (int)Volume.Value, Bypass.IsChecked == true);
            preferences.Sound = mix;
            if (engine != null) engine.Settings = mix;
            int index = mix.PresetIndex;
            Balanced.IsChecked = index == 0;
            Footsteps.IsChecked = index == 1;
            WindCut.IsChecked = index == 2;
            Bypass.Content = mix.Bypass ? "Enable effects" : "Bypass";
            Bypass.Foreground = ColorOf(mix.Bypass ? "Gold" : "Text");
            PlotLabel.Text = mix.Bypass ? "BYPASSED" : index < 0 ? "CUSTOM   /   dB" : "GAIN   /   dB";
            Plot.Update(mix, plotRate);
            if (IsLoaded) Dirty();
        }

        void RefreshDevices(object sender, RoutedEventArgs e) => Refresh(null);
        internal void Refresh(List<Device> fixture)
        {
            updating = true;
            var sourceId = SourceDevice?.Id ?? preferences.SourceId;
            var outputId = OutputDevice?.Id ?? preferences.OutputId;
            List<Device> devices;
            try { devices = fixture ?? Wasapi.List(); }
            catch (Exception)
            {
                devices = new List<Device>();
            }
            SourceBox.ItemsSource = devices;
            OutputBox.ItemsSource = devices.ToList();
            var output = devices.FirstOrDefault(d => d.Id == outputId);
            if (output == null && string.IsNullOrEmpty(outputId))
                output = devices.FirstOrDefault(d => d.Headphones && d.Default) ??
                         devices.FirstOrDefault(d => d.Headphones) ??
                         devices.FirstOrDefault(d => !d.Cable && d.Default);
            OutputBox.SelectedItem = output;
            SourceBox.SelectedItem = devices.FirstOrDefault(d => d.Id == sourceId) ??
                (string.IsNullOrEmpty(sourceId) ? devices.FirstOrDefault(d => d.Cable && d != output) : null);
            updating = false;
            ShowRouting();
        }

        void RoutingChanged(object sender, SelectionChangedEventArgs e)
        {
            if (updating) return;
            preferences.SourceId = SourceDevice?.Id ?? "";
            preferences.OutputId = OutputDevice?.Id ?? "";
            Dirty();
            ShowRouting();
        }

        void ShowRouting()
        {
            SourceBox.ToolTip = SourceDevice?.Name;
            OutputBox.ToolTip = OutputDevice?.Name;
            bool same = SourceDevice != null && SourceDevice.Id == OutputDevice?.Id;
            bool missing = OutputDevice == null;
            RouteHint.Foreground = ColorOf(same ? "Warning" : "Muted");
            if (OutputBox.Items.Count == 0) RouteHint.Text = "No playback devices found. Connect your headphones and refresh.";
            else if (missing) RouteHint.Text = "Choose your headphones. If missing, reconnect them and refresh.";
            else if (same) RouteHint.Text = "Choose different devices for PUBG and your headphones to prevent feedback.";
            else if (SourceDevice == null) RouteHint.Text = "For live audio, route PUBG to CABLE Input or a separate silent output. See Setup guide.";
            else if (!SourceDevice.Cable) RouteHint.Text = "Route PUBG to this output. Physical speakers may also play the original sound.";
            else RouteHint.Text = "Set PUBG’s output to this cable in Volume mixer. Keep headphones as the default.";
            TestButton.IsEnabled = !missing;
            StartButton.IsEnabled = !missing && !same;
            StartLabel.Text = SourceDevice == null ? "SET UP LIVE AUDIO" : "START LIVE AUDIO";
            if (same) SetStatus("CHECK ROUTE", "Use separate playback devices. Test audio is still available.", "Warning");
            else if (missing) SetStatus("CHECK ROUTE", "Refresh devices after connecting or changing your audio hardware.", "Warning");
            else if (SourceDevice == null) SetStatus("STANDBY", "Try Test audio now, or choose a game device for live play.");
            else SetStatus("READY", "Start at low volume. All audio from the selected game device will be processed.");
        }

        void SetStatus(string state, string message, string color = "Muted")
        {
            StateText.Text = state; Status.Text = message;
            Indicator.Fill = ColorOf(color);
            StateText.Foreground = ColorOf(color == "Muted" ? "Text" : color);
        }

        void TestClick(object sender, RoutedEventArgs e) => Toggle(true);
        void StartClick(object sender, RoutedEventArgs e) => Toggle(false);
        void Toggle(bool preview)
        {
            if (engine != null)
            {
                engine.Cancel();
                StartButton.IsEnabled = TestButton.IsEnabled = false;
                return;
            }
            if (!preview && SourceDevice == null) { ShowGuide(this, null); return; }
            if (OutputDevice == null || (!preview && SourceDevice.Id == OutputDevice.Id)) { ShowRouting(); return; }
            engine = new Engine(preview ? null : SourceDevice, OutputDevice, preferences.Sound);
            SourceBox.IsEnabled = OutputBox.IsEnabled = RefreshButton.IsEnabled = false;
            StartButton.IsEnabled = !preview;
            TestButton.IsEnabled = preview;
            if (!preview) StartLabel.Text = "STOP LIVE AUDIO";
            TestLabel.Text = preview ? "Stop test" : "Test audio";
            TestIcon.Data = Geometry.Parse(preview ? "M0,0 H11 V11 H0 Z" : "M0,0 L10,6 L0,12 Z");
            SetStatus("STARTING", "Opening Windows audio devices…", "Gold");
            engine.Start();
            pulse.Start();
        }

        void Tick(object sender, EventArgs e)
        {
            if (engine.Done)
            {
                pulse.Stop();
                string error = engine.Error;
                bool preview = engine.Preview;
                engine.Dispose();
                engine = null;
                SourceBox.IsEnabled = OutputBox.IsEnabled = RefreshButton.IsEnabled = true;
                TestLabel.Text = "Test audio";
                TestIcon.Data = Geometry.Parse("M0,0 L10,6 L0,12 Z");
                RateText.Text = "";
                Meter.Update(0, 0);
                ShowRouting();
                if (error != null) SetStatus("AUDIO ERROR", error, "Warning");
                else if (!preview) SetStatus("STOPPED", "To hear PUBG directly, restore its output to Default in Volume mixer.");
                return;
            }
            if (engine.Rate == 0) return;
            if (plotRate != engine.Rate)
            {
                plotRate = engine.Rate;
                Plot.Update(preferences.Sound, plotRate);
            }
            RateText.Text = (plotRate / 1000.0).ToString("0.##") + " kHz   /   STEREO";
            Meter.Update(engine.Left, engine.Right);
            if (engine.Preview)
            {
                if (preferences.Sound.Volume == 0) SetStatus("TEST MUTED", "Raise Headphone level to hear the test.", "Gold");
                else if (preferences.Sound.Bypass) SetStatus("TEST AUDIO", "Original sound. Choose Enable effects to compare.", "Gold");
                else SetStatus("TEST AUDIO", "Simulated steps move left to right. Use Bypass to compare.", "Gold");
            }
            else if (!engine.HasSignal)
                SetStatus("WAITING", "No signal. Check PUBG output and volume in Volume mixer.", "Gold");
            else if (preferences.Sound.Volume == 0)
                SetStatus("MUTED", "Raise Headphone level to hear the game.", "Gold");
            else if (preferences.Sound.Bypass)
                SetStatus("BYPASSED", "Playing original audio with output level and peak ceiling.", "Gold");
            else SetStatus("LIVE", "Enhancing the selected game device.", "Good");
        }

        void ShowGuide(object sender, RoutedEventArgs e)
        {
            previousFocus = Keyboard.FocusedElement;
            Guide.Visibility = Visibility.Visible;
            Body.IsEnabled = false;
            DoneButton.Focus();
        }
        void HideGuide(object sender, RoutedEventArgs e)
        {
            Guide.Visibility = Visibility.Collapsed;
            Body.IsEnabled = true;
            if (previousFocus != null) Keyboard.Focus(previousFocus);
        }
        void WindowKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && Guide.IsVisible) { HideGuide(sender, e); e.Handled = true; }
            if (e.Key == Key.F1 && !Guide.IsVisible) { ShowGuide(sender, e); e.Handled = true; }
        }

        void OpenMixer(object sender, RoutedEventArgs e) => OpenLink("ms-settings:apps-volume");
        void CableInfo(object sender, RoutedEventArgs e) => OpenLink("https://vb-audio.com/Cable/");
        void OpenLink(string uri)
        {
            try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); }
            catch (Exception) { MessageBox.Show(this, "Could not open " + uri, "StepSignal"); }
        }
        void Minimize(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);
        void Maximize(object sender, RoutedEventArgs e)
        {
            if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
            else SystemCommands.MaximizeWindow(this);
        }
        void ExitApp(object sender, RoutedEventArgs e) => Close();
    }
}
