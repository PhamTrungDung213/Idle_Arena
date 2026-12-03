using System;
using System.Collections.Generic;
using UnityEngine;

namespace AIArena.Data
{
    [Serializable]
    public struct WindowPreset
    {
        public string Name;
        public int Width;
        public int Height;
        public WindowLayoutMode LayoutMode;
        public WindowAnchorMode DefaultAnchor;
    }

    [CreateAssetMenu(fileName = "WindowPresetsConfig", menuName = "AI Arena/Config/Window Presets Config")]
    public sealed class WindowPresetsConfig : ScriptableObject
    {
        public int DefaultPresetIndex = 0;

        public List<WindowPreset> Presets = new()
        {
            new WindowPreset { Name = "Vuông Tiêu Chuẩn 720×720 (Mặc định)", Width = 720, Height = 720, LayoutMode = WindowLayoutMode.CornerBox, DefaultAnchor = WindowAnchorMode.CenterFree },
            new WindowPreset { Name = "Vuông Gọn 640×640 (2× Pixel)", Width = 640, Height = 640, LayoutMode = WindowLayoutMode.CornerBox, DefaultAnchor = WindowAnchorMode.BottomRight },
            new WindowPreset { Name = "Vuông Vừa 840×840", Width = 840, Height = 840, LayoutMode = WindowLayoutMode.CornerBox, DefaultAnchor = WindowAnchorMode.CenterFree },
            new WindowPreset { Name = "Vuông Lớn 960×960 (3× Pixel)", Width = 960, Height = 960, LayoutMode = WindowLayoutMode.CornerBox, DefaultAnchor = WindowAnchorMode.CenterFree },
            new WindowPreset { Name = "Vuông Rất Lớn 1024×1024", Width = 1024, Height = 1024, LayoutMode = WindowLayoutMode.CornerBox, DefaultAnchor = WindowAnchorMode.CenterFree },
            new WindowPreset { Name = "Vuông Siêu Lớn 1120×1120", Width = 1120, Height = 1120, LayoutMode = WindowLayoutMode.CornerBox, DefaultAnchor = WindowAnchorMode.CenterFree },
            new WindowPreset { Name = "Vuông 2K/4K 1280×1280 (4× Pixel)", Width = 1280, Height = 1280, LayoutMode = WindowLayoutMode.CornerBox, DefaultAnchor = WindowAnchorMode.CenterFree }
        };
    }
}
