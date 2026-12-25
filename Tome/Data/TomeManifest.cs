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

using GamebananaAPI.Data;
using System.IO;
using System.Text.Json.Serialization;
using Tome.Models;
using Tome.Services;

namespace Tome.Data;

/// <summary>Managed mod installations.</summary>
public sealed class TomeManifest
{
    /// <summary>Path to the game folder.</summary>
    [JsonPropertyName("gamePath")]
    public required string GamePath { get; set; }

    /// <summary>Default filters to use in search, featured, top submissions.</summary>
    [JsonPropertyName("defaultFilters")]
    public Visibility DefaultFilters { get; set; } = Visibility.Show;

    /// <summary>All installed mods, keyed by an ID (can be the Gamebanana submission ID or a random value for a local mod).</summary>
    [JsonPropertyName("modsV2")]
    public OrderedDictionary<UInt128, InstalledMod> Mods { get; set; } = [];

    /// <summary>Installed mods which are prone to conflicts, like skins and some model/texture replacements (key: category ID, value: mod IDs).</summary>
    [JsonPropertyName("installedConflictableModsV2")]
    public Dictionary<int, List<UInt128>> InstalledConflictableMods { get; set; } = [];

    internal bool Migrate(int lastUpdatedBy)
    {
        if (lastUpdatedBy != 1)
            return lastUpdatedBy > 1;

        System.Windows.MessageBox.Show("When updating from v1.0.0-preview.2, it's HIGHLY recommended to reinstall all your mods to " +
                                       "adjust for the new mod reordering feature.", "Mod reordering notice",
                                       System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
        return true;
    }

    public bool IsInOrder(List<UInt128> targetOrder, DeadlockService deadlock)
    {
        int count = targetOrder.Count;
        if (count != Mods.Count)
            return false;

        HashSet<string> knownFiles = [.. Mods.SelectMany(static pair => pair.Value.Files.Select(static file => file.RelativePath))];
        string addonsPath = deadlock.GetAddonsPath(GamePath);

        int additionalFiles = 0;
        bool isOrdered = true;

        for (int i = 0; i < count; i++)
        {
            UInt128 orderModId = targetOrder[i];
            (UInt128 installedModKey, InstalledMod installedMod) = Mods.GetAt(i);

            if (installedModKey != orderModId)
            {
                isOrdered = false;
                break;
            }

            int modFiles = installedMod.Files.Count;
            for (int j = 0; j < modFiles; j++)
            {
                int targetModFileNumber;
                do
                {
                    targetModFileNumber = i + j + additionalFiles + 1;
                    string fileName = $"pak{targetModFileNumber:D2}_dir.vpk";

                    if (knownFiles.Contains(fileName)
                        || !File.Exists(Path.Combine(addonsPath, fileName)))
                        break;

                    additionalFiles++;
                } while (true);

                int fileIndex = int.Parse(installedMod.Files[j].RelativePath[^10..^8]);
                if (fileIndex != targetModFileNumber)
                {
                    isOrdered = false;
                    break;
                }
            }

            additionalFiles += modFiles - 1;
            if (!isOrdered)
                break;
        }

        return isOrdered;
    }
}

/// <summary>Entry for an installed mod.</summary>
public sealed class InstalledMod
{
    /// <summary>The user-readable name of the mod.</summary>
    [JsonPropertyName("name")]
    public required string Name { get; set; }

    /// <summary>The user-readable name of the mod's author.</summary>
    [JsonPropertyName("author")]
    public required string? Author { get; set; }

    /// <summary>Gamebanana submission metadata. If <see langword="null"/>, this is a local mod.</summary>
    [JsonPropertyName("gamebananaSubmission")]
    public required GamebananaSubmission? GamebananaSubmission { get; set; }

    /// <summary>The files associated with this mod.</summary>
    [JsonPropertyName("files")]
    public required List<InstalledModFile> Files { get; init; }
}

public sealed class InstalledModFile
{
    /// <summary>Relative path to the vpk file from the 'Deadlock\game\citadel\addons' directory.</summary>
    [JsonPropertyName("relativePath")]
    public required string RelativePath { get; set; }

    /// <summary>The original MD5 file checksum.</summary>
    [JsonPropertyName("md5Checksum")]
    public required string Md5Checksum { get; set; }

    /// <summary>Gamebanana file metadata. If <see langword="null"/>, this is a local mod.</summary>
    [JsonPropertyName("gamebananaFile")]
    public required GamebananaFile? GamebananaFile { get; set; }
}

public sealed class GamebananaSubmission
{
    /// <summary>The Gamebanana submission ID.</summary>
    [JsonPropertyName("id")]
    public required int Id { get; set; }

    /// <summary>The Gamebanana submission type (Mod/Sound).</summary>
    [JsonPropertyName("type")]
    public required string Type { get; set; }

    /// <summary>The Gamebanana submission category.</summary>
    [JsonPropertyName("categoryType")]
    public required string? CategoryType { get; set; }

    /// <summary>The full Gamebanana submission category (ID) branch.</summary>
    [JsonPropertyName("categoryBranch")]
    public required List<int> CategoryBranch { get; set; }
}

public sealed class GamebananaFile
{
    /// <summary>The Gamebanana file ID.</summary>
    [JsonPropertyName("id")]
    public required int Id { get; set; }

    /// <summary>The original file name from Gamebanana.</summary>
    [JsonPropertyName("name")]
    public required string Name { get; set; }

    /// <summary>The date the file was uploaded to Gamebanana.</summary>
    [JsonPropertyName("uploadDate")]
    public required DateTime UploadDate { get; set; }

    /// <summary>The original MD5 archive checksum.</summary>
    [JsonPropertyName("archiveMd5Checksum")]
    public required string ArchiveMd5Checksum { get; set; }
}
