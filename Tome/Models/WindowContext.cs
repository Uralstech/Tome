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
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Tome.Data;

namespace Tome.Models;

public class BaseWindowContext(TomeTheme theme)
{
    public TomeTheme Theme { get; set; } = theme;
}

public class ModInfoWindowContext(TomeTheme theme, SubmissionProfile submission) : BaseWindowContext(theme)
{
    public SubmissionProfile Mod { get; set; } = submission;
}

public class MainWindowContext(TomeTheme theme) : BaseWindowContext(theme), INotifyPropertyChanged
{
    public bool CurrentIsInstalledList
    {
        get;
        set
        {
            if (field == value)
                return;

            field = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CurrentIsNotInstalledList));
        }
    }

    public bool CurrentIsNotInstalledList => !CurrentIsInstalledList;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string propertyName = "") =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
