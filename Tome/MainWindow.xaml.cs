// Copyright 2026 URAV ADVANCED LEARNING SYSTEMS PRIVATE LIMITED
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
//     http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

using GamebananaAPI.Data.Submission;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Tome.Data;
using Tome.Models;
using Tome.Services;

namespace Tome;

public sealed partial class MainWindow : Window
{
    private readonly FileService _files;
    private readonly DeadlockService _deadlock;
    private readonly GamebananaService _gamebanana;

    private readonly SemaphoreSlim _getSemaphore = new(1, 1);
    private readonly ObservableCollection<ListedMod> _modsList = [];

    private readonly ModActions _pendingActions = [];
    private readonly List<UInt128> _pendingOrder = [];

    private new MainWindowContext DataContext
    {
        get => (MainWindowContext)base.DataContext;
        set => base.DataContext = value;
    }

    private TomeManifest _manifest = null!;
    private MenuItem _defaultFilterMenu = null!;
    private LockToggleButton? _currentCategory = null;

    private (int Id, string Type)? _deeplinkedSub = null;

    public MainWindow(FileService files, DeadlockService deadlock, GamebananaService gamebanana)
    {
        InitializeComponent();

        _files = files;
        _deadlock = deadlock;
        _gamebanana = gamebanana;
        ModsGrid.ItemsSource = _modsList;

        DataContext = new MainWindowContext(App.Theme);
    }

    public void Show(int subId, string? subType)
    {
        _deeplinkedSub = !string.IsNullOrEmpty(subType) && subId > 0
            ? (subId, subType) : null;

        Show();
    }

    private void Window_ContentRendered(object sender, EventArgs e)
    {
        if (!InitializeManifest(out TomeMeta? manifestMeta))
            return;

        if (manifestMeta is { LastUpdatedBy: < VersionInfo.BuildId })
        {
            if (!_manifest.Migrate(manifestMeta.LastUpdatedBy))
            {
                MessageBox.Show(this, "This version of Tome cannot migrate the existing manifest, please downgrade to a previous version. " +
                                      "You can upgrade to a newer version after migration is successfully completed.",
                                      "Unsupported manifest version", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            _files.SaveManifest(_manifest);
        }

        PatchInstall();
        VerifyManifest();
        ResetPendingOrder();

        FilterChange_Click(null, null);

        if (_deeplinkedSub is (int deeplinkedSubId, string deeplinkedSubType))
        {
            OpenDeepLink(deeplinkedSubId, deeplinkedSubType);
            _deeplinkedSub = null;
            return;
        }

        FeaturedButton.IsChecked = true;
        Category_Click(FeaturedButton, null);
    }

    protected override void OnClosed(EventArgs e)
    {
        _getSemaphore.Dispose();
        base.OnClosed(e);
    }

    #region Core Initialization

    private bool InitializeManifest(out TomeMeta? meta)
    {
        if (_files.TryGetManifest(out TomeManifest? manifest, out meta)
            && _deadlock.VerifyDeadlockInstallation(manifest.GamePath))
        {
            _manifest = manifest;
            return true;
        }

        if (!_deadlock.TryGetDeadlockPath(out string? deadlockPath)
            || !_deadlock.VerifyDeadlockInstallation(deadlockPath))
        {
            MessageBox.Show(this, "Could not find a Deadlock installation. Please select it manually.",
                                  "Could not find Deadlock", MessageBoxButton.OK, MessageBoxImage.Exclamation);

            if (!TryRequestDeadlockFolder(null, out deadlockPath)
                || !_deadlock.VerifyDeadlockInstallation(deadlockPath))
            {
                MessageBox.Show(this, "The provided path could not be verified, quitting.",
                                      "Invalid path", MessageBoxButton.OK, MessageBoxImage.Error);

                Application.Current.Shutdown();
                return false;
            }
        }
        else
        {
            MessageBox.Show(this, $"Deadlock successfully detected at: {deadlockPath}",
                                  "Deadlock found", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        manifest ??= new TomeManifest { GamePath = string.Empty };
        manifest.GamePath = deadlockPath;

        _files.SaveManifest(manifest);
        _manifest = manifest;
        return true;
    }

    private void VerifyManifest()
    {
        if (_deadlock.VerifyManifest(_manifest, out ManifestVerificationFailures? failures))
            return;

        MessageBoxResult result = MessageBox.Show(this, $"Multiple warnings while verifying mod list:\n{failures.Message}" +
                                                        $"\nThis may cause incorrect mod loading and create conflicts. Delete all problematic mods? " +
                                                        $"Problematic mods detected to be *outside* of the game's managed \\addons directory will not be deleted.",
                                                        "Failed mod list verification", MessageBoxButton.YesNo, MessageBoxImage.Error);

        if (result == MessageBoxResult.Yes)
        {
            result = MessageBox.Show(this, $"All problematic mods installed in '{_deadlock.GetAddonsPath(_manifest.GamePath)}' will be deleted " +
                                           "after being backed up. Continue?", "Are you sure?", MessageBoxButton.YesNo, MessageBoxImage.Stop);
        }

        if (result != MessageBoxResult.Yes)
            return;

        SaveFileDialog dialog = new()
        {
            Title = "Backup all problematic mods",
            CheckPathExists = true,
            AddExtension = true,
            FileName = "mods.zip",
            Filter = "ZIP Archive (*.zip)|*.zip"
        };

        if (dialog.ShowDialog() != true)
        {
            MessageBox.Show(this, "Your mods were not deleted as the operation was cancelled.",
                                  "Operation cancelled", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            _deadlock.ClearManifestFailures(_manifest, failures, dialog.FileName);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Operation failed",
                                  MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void PatchInstall(bool isRetry = false)
    {
        try
        {
            _deadlock.PatchDeadlockGameInfo(_manifest.GamePath, out bool corruptWithBackup);
            if (!corruptWithBackup)
                return;

            if (isRetry)
            {
                MessageBox.Show(this, "Please check if Tome has updates or raise an issue on GitHub.", "Patch failed",
                                      MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            MessageBoxResult result = MessageBox.Show(this, "Your Deadlock installation's gameinfo.gi file may be corrupted. " +
                                                            "Restore to a previous version and try patching again?", "Could not patch Deadlock",
                                                            MessageBoxButton.YesNo, MessageBoxImage.Error, MessageBoxResult.Yes);

            if (result != MessageBoxResult.Yes)
                return;

            _deadlock.RestoreGameInfo(_manifest.GamePath);
            MessageBox.Show(this, "gameinfo.gi was restored from a backup. Patching again...", "gameinfo.gi restored",
                                  MessageBoxButton.OK, MessageBoxImage.Information);

            PatchInstall(isRetry: true);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Could not patch Deadlock",
                                  MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private bool TryRequestDeadlockFolder(string? existing, [NotNullWhen(true)] out string? path)
    {
        path = null;
        OpenFolderDialog dialog = new()
        {
            InitialDirectory = existing,
            Title = "Select the Deadlock folder"
        };

        if (dialog.ShowDialog() != true)
            return false;

        path = dialog.FolderName;
        return true;
    }

    private void ResetPendingOrder()
    {
        _pendingOrder.Clear();
        foreach ((UInt128 id, _) in _manifest.Mods)
            _pendingOrder.Add(id);
    }

    #endregion

    #region MenuBar

    private void MenuItem_Loaded(object sender, RoutedEventArgs e) =>
        _defaultFilterMenu = (MenuItem)sender;

    private void UpdateGamePath_Click(object sender, RoutedEventArgs e)
    {
        if (!TryRequestDeadlockFolder(_manifest.GamePath, out string? deadlockPath)
            || Path.GetFullPath(deadlockPath) == Path.GetFullPath(_manifest.GamePath))
            return;

        if (!_deadlock.VerifyDeadlockInstallation(deadlockPath))
        {
            MessageBox.Show(this, "The provided path could not be verified.",
                                  "Invalid path", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        if (_manifest.Mods.Count > 0)
        {
            MessageBoxResult result = MessageBox.Show(this, "The mods list managed by Tome will be cleared when switching to a different Deadlock installation.",
                                                            "Clear mods list?", MessageBoxButton.YesNo);

            if (result == MessageBoxResult.No)
                return;

            _manifest.Mods.Clear();
        }

        _manifest.GamePath = deadlockPath;
        _files.SaveManifest(_manifest);

        _pendingActions.Clear();
        if (DataContext.CurrentIsInstalledList)
            _modsList.Clear();

        ResetPendingOrder();
        PatchInstall();
    }

    private void ViewGamePath_Click(object sender, RoutedEventArgs e) => UrlUtil.OpenFile(_manifest.GamePath);

    private void FilterChange_Click(object? sender, RoutedEventArgs? e)
    {
        if (sender is MenuItem menuItem
            && menuItem.Tag is GamebananaAPI.Data.Visibility newFilter)
        {
            _manifest.DefaultFilters = newFilter;
            _files.SaveManifest(_manifest);
        }

        ItemCollection menuItems = _defaultFilterMenu.Items;
        for (int i = 0; i < menuItems.Count; i++)
        {
            ((MenuItem)menuItems[i]).IsChecked =
                (int)_manifest.DefaultFilters == i;
        }
    }

    private void GitHub_Click(object sender, RoutedEventArgs e) =>
        UrlUtil.Open("https://github.com/Uralstech/Tome");

    private void LaunchDeadlock_Click(object sender, RoutedEventArgs e) =>
        _deadlock.LaunchDeadlock();

    #endregion

    #region Search

    private void Search_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Return))
            return;

        e.Handled = true;
        SearchSafe(SearchBox.Text);
    }

    private void Search_Click(object sender, RoutedEventArgs e) =>
        SearchSafe(SearchBox.Text);

    public void OpenDeepLink(int submissionId, string submissionType) =>
        SearchSafe($"$typeId:{submissionType},{submissionId}");

    private void SearchSafe(string query)
    {
        SetCurrentCategory(null);
        RunModsUpdateSafe(() =>
            _gamebanana.SearchAsync(query, _manifest.DefaultFilters));
    }

    #endregion

    #region Categories

    private void Category_Click(object sender, RoutedEventArgs? e)
    {
        if (sender is not LockToggleButton selectedButton
            || selectedButton.IsChecked != true)
            return;

        selectedButton.IsLocked = true;
        SetCurrentCategory(selectedButton);

        if (ReferenceEquals(sender, FeaturedButton))
            RunModsUpdateSafe(() => _gamebanana.GetFeaturedAsync(_manifest.DefaultFilters));
        else if (ReferenceEquals(sender, TopSubmissionsButton))
            RunModsUpdateSafe(() => _gamebanana.GetTopSubmissionsAsync(_manifest.DefaultFilters));
        else if (ReferenceEquals(sender, InstalledAndPendingButton))
            RunModsUpdateSafe(GetInstalledAndPendingSubmissionsAsync);
    }

    private void SetCurrentCategory(LockToggleButton? newChecked)
    {
        if (ReferenceEquals(_currentCategory, newChecked))
            return;

        bool isInstalledList = ReferenceEquals(newChecked, InstalledAndPendingButton);
        if (isInstalledList)
            CollectionViewSource.GetDefaultView(ModsGrid.ItemsSource).SortDescriptions.Clear();
        
        DataContext.CurrentIsInstalledList = isInstalledList;

        _currentCategory?.LockOff(false);
        _currentCategory = newChecked;
    }

    private async Task<IEnumerable<ListedMod>> GetInstalledAndPendingSubmissionsAsync()
    {
        Dictionary <UInt128, ListedMod> pending = new(_pendingActions
            .Select(kvp => new KeyValuePair<UInt128, ListedMod>(kvp.Key, kvp.Value.Mod)));

        List<Task<ListedMod>> tasks = new(_manifest.Mods.Count);
        Task<ListedMod> ProcessInstalled(UInt128 id, InstalledMod installed)
        {
            return installed.GamebananaSubmission is not GamebananaSubmission gbMetadata
                ? Task.FromResult<ListedMod>(new OfflineListedMod(id, installed, _manifest))
                : Task.Run(async () =>
                {
                    SubmissionProfile submission = await _gamebanana.GetSubmissionAsync(gbMetadata.Id, gbMetadata.Type);
                    return (ListedMod)new OnlineListedMod(submission, gbMetadata.Type);
                });
        }

        foreach (UInt128 id in _pendingOrder)
        {
            tasks.Add(pending.Remove(id, out ListedMod? pendingMod)
                ? Task.FromResult(pendingMod)
                : ProcessInstalled(id, _manifest.Mods[id]));
        }

        return await Task.WhenAll(tasks);
    }

    private async void RunModsUpdateSafe(Func<Task<IEnumerable<ListedMod>>> func)
    {
        await _getSemaphore.WaitAsync();
        try
        {
            _modsList.Clear();
            IEnumerable<ListedMod> mods = await func();

            List<Task<ListedMod>> tasks = [];
            foreach (ListedMod listing in mods)
            {
                if (_pendingActions.TryGetValue(listing.Id, out ModAction? pending))
                {
                    tasks.Add(Task.FromResult(pending.Mod));
                    continue;
                }

                if (!_manifest.Mods.TryGetValue(listing.Id, out InstalledMod? installedMod))
                {
                    tasks.Add(Task.FromResult(listing));
                    continue;
                }

                if (installedMod.GamebananaSubmission is null)
                {
                    tasks.Add(Task.FromResult<ListedMod>(new OfflineListedMod(listing.Id, installedMod, _manifest)
                    {
                        Install = true,
                        HasUpdate = false,
                    }));
                    continue;
                }

                tasks.Add(Task.Run(async () => listing with
                {
                    Install = true,
                    HasUpdate = await _gamebanana.CheckUpdateAsync(installedMod),
                }));
            }

            foreach (ListedMod listing in await Task.WhenAll(tasks))
                _modsList.Add(listing);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Operation failed",
                                  MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _getSemaphore.Release();
        }
    }

    #endregion

    #region Mod Management

    private void ModsInfo_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button
            || button.Tag is not ListedMod mod)
            return;

        if (mod.IsLocal || mod is not OnlineListedMod onlineMod)
        {
            MessageBox.Show(this, "Tome cannot fetch information about locally installed mods.",
                                  "Cannot fetch details for local mod", MessageBoxButton.OK, MessageBoxImage.Error);

            return;
        }

        ShowModInfoSafeAsync(onlineMod.SubmissionId, onlineMod.SubmissionType);
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingActions.Count == 0
            && (_pendingOrder.Count == 0 || _manifest.IsInOrder(_pendingOrder, _deadlock)))
        {
            MessageBox.Show(this, "There are no pending changes to apply.", "No changes to apply",
                                  MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        List<UInt128> cleanPendingOrder = [.. _pendingOrder.Where(id =>
            !_pendingActions.TryGetValue(id, out ModAction? pendingAction) || pendingAction.Type != ModActionType.Delete)];

        bool? result = new Downloads(_pendingActions, cleanPendingOrder, _manifest)
        {
            Owner = this,
        }.ShowDialog();

        if (result != true)
            return;

        ResetPendingOrder();
        _pendingActions.Clear();

        InstalledAndPendingButton.IsChecked = true;
        Category_Click(InstalledAndPendingButton, null);
    }

    private void AddLocalMod_Click(object sender, RoutedEventArgs e)
    {
        AddLocalMod localMod = new(_manifest, _pendingActions)
        {
            Owner = this,
        };

        if (localMod.ShowDialog() != true)
            return;

        bool isUpdate = localMod.Replacing is not null;
        UInt128 id = localMod.Replacing ?? CryptographyUtil.GetUniqueId();

        ModActionType actionType = isUpdate
            ? ModActionType.Update : ModActionType.Install;

        _pendingActions[id] = new ModAction(
            actionType,
            new OfflineListedMod(
                id,
                localMod.ModPath.Text,
                localMod.ModName.Text,
                string.IsNullOrEmpty(localMod.ModAuthor.Text) ? null : localMod.ModAuthor.Text)
            {
                Install = true,
                HasUpdate = isUpdate,
                Update = isUpdate,
            });

        if (!isUpdate)
            _pendingOrder.Add(id);

        InstalledAndPendingButton.IsChecked = true;
        Category_Click(InstalledAndPendingButton, null);
    }

    private void InstallToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox checkbox
            || checkbox.Tag is not ListedMod mod)
            return;

        mod.Install = checkbox.IsChecked ?? false;
        ModActionType requestedActionType = mod.Install
            ? ModActionType.Install : ModActionType.Delete;

        ModAction action = new(requestedActionType, mod);
        if (_pendingActions.TryAdd(mod.Id, action))
        {
            if (requestedActionType is ModActionType.Install)
                _pendingOrder.Add(mod.Id);
            return;
        }

        ModActionType pendingActionType = _pendingActions[mod.Id].Type;
        if (pendingActionType is ModActionType.Update)
        {
            _pendingActions[mod.Id] = action;
            return;
        }

        if ((pendingActionType is ModActionType.Install && requestedActionType is ModActionType.Delete)
            || (pendingActionType is ModActionType.Delete && requestedActionType is ModActionType.Install))
        {
            _pendingActions.Remove(mod.Id);
            if (pendingActionType is ModActionType.Install)
            {
                if (DataContext.CurrentIsInstalledList)
                    _modsList.Remove(mod);
                
                _pendingOrder.Remove(mod.Id);
            }

            return;
        }

        MessageBox.Show(this, $"Unexpected pending action {pendingActionType} + requested action {requestedActionType}",
                              "Unexpected error", MessageBoxButton.OK);
    }

    private void UpdateToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox checkbox
            || checkbox.Tag is not ListedMod mod)
            return;

        mod.Update = checkbox.IsChecked ?? false;

        if (mod.Update)
            _pendingActions[mod.Id] = new ModAction(ModActionType.Update, mod);
        else if (_pendingActions.TryGetValue(mod.Id, out ModAction? pendingAction)
            && pendingAction.Type == ModActionType.Update)
            _pendingActions.Remove(mod.Id);
    }

    private async void ShowModInfoSafeAsync(int id, string type)
    {
        await _getSemaphore.WaitAsync();
        try
        {
            SubmissionProfile submission = await _gamebanana.GetSubmissionAsync(id, type);
            ModInfo modInfoWindow = new(submission)
            {
                Owner = this,
            };

            modInfoWindow.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Operation failed",
                                  MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _getSemaphore.Release();
        }
    }

    private void MoveInstalledModUp_Click(object sender, RoutedEventArgs e) =>
        MoveInstalledMod(e, -1);

    private void MoveInstalledModDown_Click(object sender, RoutedEventArgs e) =>
        MoveInstalledMod(e, 1);

    private void MoveInstalledMod(RoutedEventArgs e, int change)
    {
        if (e.Source is not Button button
            || button.Tag is not ListedMod mod)
            return;

        int index = _modsList.IndexOf(mod);
        if (index < 0)
            return;

        int newIndex = index + change;
        if (newIndex < 0 || newIndex >= _modsList.Count)
            return;

        _modsList.Move(index, newIndex);

        _pendingOrder.RemoveAt(index);
        _pendingOrder.Insert(newIndex, mod.Id);
    }

    #endregion
}