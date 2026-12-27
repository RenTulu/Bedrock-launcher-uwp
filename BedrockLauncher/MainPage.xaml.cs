using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using BedrockLauncher.Models;
using BedrockLauncher.Services;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.System;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Navigation;

namespace BedrockLauncher
{
    public sealed partial class MainPage : Page
    {
        private readonly AddonLibrary _library = new AddonLibrary();
        private readonly MicrosoftAuth _auth = new MicrosoftAuth();
        private readonly ObservableCollection<AddonItem> _addons = new ObservableCollection<AddonItem>();
        private readonly ObservableCollection<FoundFile> _found = new ObservableCollection<FoundFile>();
        private static readonly HttpClient Http = CreateHttpClient();
        private CancellationTokenSource _authCancel;
        private bool _signedIn;
        private bool _signOutArmed;

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("BedrockLauncherXbox/1.0");
            return client;
        }

        private string _view = "home";
        private Action _overlayPrimaryAction;
        private Action _overlaySecondaryAction;
        private AddonItem _pendingRemove;
        private bool _busy;

        public MainPage()
        {
            InitializeComponent();
            AddonList.ItemsSource = _addons;
            FoundList.ItemsSource = _found;
            Loaded += MainPage_Loaded;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            SystemNavigationManager.GetForCurrentView().BackRequested += OnBackRequested;
            Window.Current.CoreWindow.KeyDown += OnKeyDown;
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            SystemNavigationManager.GetForCurrentView().BackRequested -= OnBackRequested;
            Window.Current.CoreWindow.KeyDown -= OnKeyDown;
            base.OnNavigatedFrom(e);
        }

        public async void HandlePendingImport()
        {
            await ImportPendingFileAsync();
        }

        private async void MainPage_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                var v = Windows.ApplicationModel.Package.Current.Id.Version;
                VersionText.Text = "Version " + v.Major + "." + v.Minor + "." + v.Build;
            }
            catch (Exception)
            {
                VersionText.Text = "";
            }

            SetLauncherVisible(false);
            await TryRestoreSessionAsync();
        }

        private async Task ImportPendingFileAsync()
        {
            if (!_signedIn)
            {
                return;
            }

            var pending = App.PendingImportFile;
            if (pending == null)
            {
                return;
            }
            App.PendingImportFile = null;
            ShowView("addons");
            await ImportFileAsync(pending);
        }

        private async Task RefreshMinecraftStatusAsync()
        {
            var status = await MinecraftBridge.ProbeAsync();
            MinecraftStatusText.Text = status.Detail;
            MinecraftStatusText.Foreground = status.Installed
                ? (Windows.UI.Xaml.Media.Brush)Application.Current.Resources["AppAccentBrush"]
                : (Windows.UI.Xaml.Media.Brush)Application.Current.Resources["AppDangerBrush"];
        }

        private async Task ReloadLibraryAsync()
        {
            _addons.Clear();
            var items = await _library.LoadAsync();
            foreach (var item in items)
            {
                _addons.Add(item);
            }
            EmptyLibraryText.Visibility = _addons.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            AddonList.Visibility = _addons.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        private void ShowView(string view)
        {
            if (!_signedIn)
            {
                return;
            }
            _view = view;
            HomeView.Visibility = view == "home" ? Visibility.Visible : Visibility.Collapsed;
            AddonsView.Visibility = view == "addons" ? Visibility.Visible : Visibility.Collapsed;
            ImportView.Visibility = view == "import" ? Visibility.Visible : Visibility.Collapsed;

            if (view == "home")
            {
                LaunchButton.Focus(FocusState.Programmatic);
            }
            else if (view == "addons")
            {
                if (_addons.Count > 0)
                {
                    AddonList.Focus(FocusState.Programmatic);
                    if (AddonList.SelectedIndex < 0)
                    {
                        AddonList.SelectedIndex = 0;
                    }
                }
                else
                {
                    SendButton.Focus(FocusState.Programmatic);
                }
            }
            else if (view == "import")
            {
                ScanButton.Focus(FocusState.Programmatic);
            }
        }

        private void NavHome_Click(object sender, RoutedEventArgs e)
        {
            ShowView("home");
        }

        private async void NavAddons_Click(object sender, RoutedEventArgs e)
        {
            await ReloadLibraryAsync();
            ShowView("addons");
        }

        private void NavImport_Click(object sender, RoutedEventArgs e)
        {
            ShowView("import");
        }

        private async void LaunchButton_Click(object sender, RoutedEventArgs e)
        {
            if (_busy)
            {
                return;
            }
            _busy = true;
            SetStatus("Launching Minecraft…");
            try
            {
                var result = await MinecraftBridge.LaunchMinecraftAsync();
                SetStatus(result.Message);
                if (!result.Success)
                {
                    ShowMessage("Minecraft isn't installed", result.Message);
                    await RefreshMinecraftStatusAsync();
                }
            }
            finally
            {
                _busy = false;
            }
        }

        private void AddonList_ItemClick(object sender, ItemClickEventArgs e)
        {
            AddonList.SelectedItem = e.ClickedItem;
        }

        private AddonItem SelectedAddon()
        {
            return AddonList.SelectedItem as AddonItem;
        }

        private async void SendButton_Click(object sender, RoutedEventArgs e)
        {
            var item = SelectedAddon();
            if (item == null)
            {
                ShowMessage("No pack selected", "Choose an imported pack first, then send it to Minecraft.");
                return;
            }
            if (_busy)
            {
                return;
            }
            _busy = true;
            SetStatus("Sending " + item.Name + " to Minecraft…");
            try
            {
                var file = await _library.GetPackFileAsync(item);
                var result = await MinecraftBridge.SendFileAsync(file);
                SetStatus(result.Message);
                ShowMessage(result.Success ? "Sent to Minecraft" : "Could not send to Minecraft", result.Message);
            }
            catch (Exception ex)
            {
                ShowMessage("Could not send to Minecraft", ex.Message);
            }
            finally
            {
                _busy = false;
            }
        }

        private void RemoveButton_Click(object sender, RoutedEventArgs e)
        {
            var item = SelectedAddon();
            if (item == null)
            {
                ShowMessage("No pack selected", "Choose an imported pack first.");
                return;
            }

            _pendingRemove = item;
            ShowConfirm(
                "Remove from this launcher?",
                "This deletes " + item.Name + " from the launcher library only. It does not remove anything already imported into Minecraft.");
        }

        private async void ScanButton_Click(object sender, RoutedEventArgs e)
        {
            if (_busy)
            {
                return;
            }
            _busy = true;
            SetStatus("Scanning storage this app can reach…");
            try
            {
                _found.Clear();
                var files = await StorageScanner.ScanAsync();
                foreach (var file in files)
                {
                    _found.Add(file);
                }
                if (_found.Count == 0)
                {
                    SetStatus("No .mcpack, .mcaddon, .mcworld, or .mctemplate files found. Copy files into this app's LocalState folder, plug in a USB drive, or download from a URL.");
                }
                else
                {
                    SetStatus("Found " + _found.Count + " file(s). Select one and import it.");
                    FoundList.SelectedIndex = 0;
                    FoundList.Focus(FocusState.Programmatic);
                }
            }
            catch (Exception ex)
            {
                ShowMessage("Scan failed", ex.Message);
            }
            finally
            {
                _busy = false;
            }
        }

        private async void BrowseButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var picker = new FileOpenPicker
                {
                    ViewMode = PickerViewMode.List,
                    SuggestedStartLocation = PickerLocationId.ComputerFolder
                };
                picker.FileTypeFilter.Add(".mcpack");
                picker.FileTypeFilter.Add(".mcaddon");
                picker.FileTypeFilter.Add(".mcworld");
                picker.FileTypeFilter.Add(".mctemplate");
                picker.FileTypeFilter.Add(".zip");

                var file = await picker.PickSingleFileAsync();
                if (file == null)
                {
                    SetStatus("File browse was cancelled, or the Xbox file picker is unavailable. Scan USB and the app folder instead.");
                    return;
                }
                await ImportFileAsync(file);
            }
            catch (Exception)
            {
                ShowMessage(
                    "File picker unavailable",
                    "Xbox does not support the folder picker, and the file picker can fail on some consoles. Use Scan USB and app folder, Device Portal, or a URL download.");
            }
        }

        private async void DownloadButton_Click(object sender, RoutedEventArgs e)
        {
            var url = (UrlBox.Text ?? "").Trim();
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                ShowMessage("Invalid URL", "Enter a full http or https address for a .mcpack, .mcaddon, .mcworld, or .mctemplate file.");
                return;
            }
            if (_busy)
            {
                return;
            }
            _busy = true;
            SetStatus("Downloading…");
            try
            {
                var response = await Http.GetAsync(uri);
                if (!response.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException("The server returned " + (int)response.StatusCode + ".");
                }

                var name = Path.GetFileName(uri.LocalPath);
                if (string.IsNullOrWhiteSpace(name) || !PackReader.IsSupportedExtension(Path.GetExtension(name)))
                {
                    name = "download.mcaddon";
                    var disposition = response.Content.Headers.ContentDisposition;
                    if (disposition != null && !string.IsNullOrWhiteSpace(disposition.FileName))
                    {
                        name = disposition.FileName.Trim('"');
                    }
                }

                var importFolder = await _library.GetImportFolderAsync();
                var target = await importFolder.CreateFileAsync(name, CreationCollisionOption.GenerateUniqueName);
                var bytes = await response.Content.ReadAsByteArrayAsync();
                await FileIO.WriteBytesAsync(target, bytes);
                await ImportFileAsync(target);
            }
            catch (Exception ex)
            {
                ShowMessage("Download failed", ex.Message);
                SetStatus("Download failed.");
            }
            finally
            {
                _busy = false;
            }
        }

        private void FoundList_ItemClick(object sender, ItemClickEventArgs e)
        {
            FoundList.SelectedItem = e.ClickedItem;
        }

        private async void ImportSelectedButton_Click(object sender, RoutedEventArgs e)
        {
            var found = FoundList.SelectedItem as FoundFile;
            if (found == null)
            {
                ShowMessage("No file selected", "Scan storage, then choose a pack file to import.");
                return;
            }
            try
            {
                var file = await StorageScanner.ResolveAsync(found);
                await ImportFileAsync(file);
            }
            catch (Exception ex)
            {
                ShowMessage("Could not open file", ex.Message);
            }
        }

        private async Task ImportFileAsync(StorageFile file)
        {
            if (file == null)
            {
                return;
            }
            SetStatus("Importing " + file.Name + "…");
            try
            {
                var item = await _library.ImportAsync(file);
                await ReloadLibraryAsync();
                ShowView("addons");
                foreach (var addon in _addons)
                {
                    if (addon.Id == item.Id)
                    {
                        AddonList.SelectedItem = addon;
                        break;
                    }
                }
                SetStatus("Imported " + item.Name + " (" + item.TypeLabel + ", v" + item.Version + ").");
            }
            catch (Exception ex)
            {
                ShowMessage("Import failed", ex.Message);
                SetStatus("Import failed.");
            }
        }

        private void OnBackRequested(object sender, BackRequestedEventArgs e)
        {
            e.Handled = true;
            GoBack();
        }

        private void OnKeyDown(CoreWindow sender, KeyEventArgs args)
        {
            if (args.VirtualKey == VirtualKey.Escape ||
                args.VirtualKey == VirtualKey.GamepadB ||
                args.VirtualKey == VirtualKey.GoBack)
            {
                args.Handled = true;
                GoBack();
            }
        }

        private void GoBack()
        {
            if (!_signedIn)
            {
                return;
            }

            if (Overlay.Visibility == Visibility.Visible)
            {
                HideOverlay();
                return;
            }

            var focused = FocusManager.GetFocusedElement() as TextBox;
            if (focused != null)
            {
                ScanButton.Focus(FocusState.Programmatic);
                return;
            }

            if (_view != "home")
            {
                ShowView("home");
            }
        }

        private void SetStatus(string text)
        {
            StatusBar.Text = text ?? "";
        }

        private void ShowMessage(string title, string body)
        {
            OverlayTitle.Text = title;
            OverlayBody.Text = body;
            OverlayPrimary.Content = "OK";
            OverlaySecondary.Visibility = Visibility.Collapsed;
            _overlayPrimaryAction = null;
            _overlaySecondaryAction = null;
            Overlay.Visibility = Visibility.Visible;
            OverlayPrimary.Focus(FocusState.Programmatic);
        }

        private void ShowConfirm(string title, string body)
        {
            OverlayTitle.Text = title;
            OverlayBody.Text = body;
            OverlayPrimary.Content = "Remove";
            OverlaySecondary.Visibility = Visibility.Visible;
            OverlaySecondary.Content = "Cancel";
            _overlayPrimaryAction = null;
            _overlaySecondaryAction = null;
            Overlay.Visibility = Visibility.Visible;
            OverlaySecondary.Focus(FocusState.Programmatic);
        }

        private void HideOverlay()
        {
            Overlay.Visibility = Visibility.Collapsed;
            _overlayPrimaryAction = null;
            _overlaySecondaryAction = null;
            _pendingRemove = null;
            if (_view == "addons")
            {
                SendButton.Focus(FocusState.Programmatic);
            }
            else if (_view == "import")
            {
                ScanButton.Focus(FocusState.Programmatic);
            }
            else
            {
                LaunchButton.Focus(FocusState.Programmatic);
            }
        }

        private async void OverlayPrimary_Click(object sender, RoutedEventArgs e)
        {
            var action = _overlayPrimaryAction;
            var removing = _pendingRemove;
            HideOverlay();
            if (removing != null)
            {
                try
                {
                    await _library.RemoveAsync(removing);
                    await ReloadLibraryAsync();
                    SetStatus("Removed " + removing.Name + " from this launcher.");
                }
                catch (Exception ex)
                {
                    ShowMessage("Could not remove pack", ex.Message);
                }
                return;
            }
            if (action != null)
            {
                action();
            }
        }

        private void OverlaySecondary_Click(object sender, RoutedEventArgs e)
        {
            var action = _overlaySecondaryAction;
            HideOverlay();
            if (action != null)
            {
                action();
            }
        }

        private async void AuthStartButton_Click(object sender, RoutedEventArgs e)
        {
            await StartSignInAsync();
        }

        private void NavSignOut_Click(object sender, RoutedEventArgs e)
        {
            if (!_signOutArmed)
            {
                _signOutArmed = true;
                NavSignOut.Content = "Press A again to sign out";
                SetStatus("Press Sign out again to clear the saved Microsoft session.");
                return;
            }

            _auth.SignOut();
            _signedIn = false;
            _signOutArmed = false;
            NavSignOut.Content = "Sign out";
            GamertagText.Text = "";
            SignedInText.Text = "";
            SetLauncherVisible(false);
            AuthStatusText.Text = "Signed out. Sign in again to use the launcher.";
            AuthStartButton.Focus(FocusState.Programmatic);
        }

        private async Task TryRestoreSessionAsync()
        {
            AuthStatusText.Text = "Checking for a saved Microsoft sign-in…";
            var restored = await _auth.TryRestoreAsync();
            if (restored.Success)
            {
                await EnterLauncherAsync(restored.Session);
                return;
            }

            AuthStatusText.Text = restored.Error ?? "Sign in with a Microsoft account that owns Minecraft Bedrock.";
            await StartSignInAsync();
        }

        private async Task StartSignInAsync()
        {
            if (_authCancel != null)
            {
                _authCancel.Cancel();
            }
            _authCancel = new CancellationTokenSource();
            var cancel = _authCancel.Token;

            AuthStartButton.IsEnabled = false;
            AuthStatusText.Text = "Requesting a Microsoft sign-in code…";
            try
            {
                var session = await _auth.StartDeviceCodeAsync();
                AuthCodeText.Text = session.UserCode;
                AuthLinkText.Text = session.VerificationUri;
                try
                {
                    AuthQrImage.Source = QrBitmap.Create(session.QrUri, 280);
                }
                catch (Exception)
                {
                    AuthQrImage.Source = null;
                }
                AuthStatusText.Text = "Waiting for you to finish sign-in at microsoft.com/link…";
                AuthStartButton.Focus(FocusState.Programmatic);

                var result = await _auth.PollDeviceCodeAsync(session, cancel);
                if (cancel.IsCancellationRequested)
                {
                    return;
                }
                if (result.Success)
                {
                    await EnterLauncherAsync(result.Session);
                    return;
                }

                AuthStatusText.Text = result.Error ?? "Sign-in failed.";
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                AuthStatusText.Text = ex.Message;
            }
            finally
            {
                AuthStartButton.IsEnabled = true;
            }
        }

        private async Task EnterLauncherAsync(AuthSession session)
        {
            _signedIn = true;
            _signOutArmed = false;
            NavSignOut.Content = "Sign out";
            var gamertag = session == null ? "" : session.Gamertag;
            GamertagText.Text = string.IsNullOrEmpty(gamertag) ? "" : "Signed in as " + gamertag;
            SignedInText.Text = GamertagText.Text;
            if (session != null && !string.IsNullOrEmpty(session.EntitlementSummary))
            {
                SignedInText.Text += "  ·  " + session.EntitlementSummary;
            }

            SetLauncherVisible(true);
            await RefreshMinecraftStatusAsync();
            await ReloadLibraryAsync();
            await ImportPendingFileAsync();
            ShowView("home");
        }

        private void SetLauncherVisible(bool visible)
        {
            AuthView.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
            NavPanel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (!visible)
            {
                HomeView.Visibility = Visibility.Collapsed;
                AddonsView.Visibility = Visibility.Collapsed;
                ImportView.Visibility = Visibility.Collapsed;
                AuthStartButton.Focus(FocusState.Programmatic);
            }
        }
    }
}
