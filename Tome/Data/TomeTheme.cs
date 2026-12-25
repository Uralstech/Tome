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

using System.Text.Json.Serialization;
using System.Windows.Media;

namespace Tome.Data;

public sealed class TomeTheme
{
    [JsonPropertyName("titleBarHex")]
    public SolidColorBrush TitleBar { get; set; } = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFFFFFF5"));

    [JsonPropertyName("titleBarForegroundHex")]
    public SolidColorBrush TitleBarForeground { get; set; } = Brushes.Black;

    [JsonPropertyName("primaryHex")]
    public SolidColorBrush Primary { get; set; } = Brushes.Beige;

    [JsonPropertyName("primaryForegroundHex")]
    public SolidColorBrush PrimaryForeground { get; set; } = Brushes.Black;

    [JsonPropertyName("secondaryHex")]
    public SolidColorBrush Secondary { get; set; } = Brushes.LightYellow;
}
