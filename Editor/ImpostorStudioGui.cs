using System;
using System.Linq;
using System.Reflection;
using ImpostorSystem.EditorTools;
using TriInspector;
using TriInspector.Elements;
using UnityEditor;
using UnityEngine;

[assembly: RegisterTriValueDrawer(typeof(ImpostorSystem.Editor.ImpostorGuiBlockDrawer), TriDrawerOrder.Drawer)]

namespace ImpostorSystem.Editor
{
    // A rect-based IMGUI section inside a Tri-Inspector window; layout(rect, false) measures, layout(rect, true) draws.
    public readonly struct ImpostorGuiBlock
    {
        private readonly Func<Rect, bool, float> layout;

        public ImpostorGuiBlock(Func<Rect, bool, float> layout)
        {
            this.layout = layout;
        }

        public float Height(float width) => layout == null ? 0f : layout(new Rect(0f, 0f, width, 0f), false);

        public void Draw(Rect rect) => layout?.Invoke(rect, true);
    }

    public sealed class ImpostorGuiBlockDrawer : TriValueDrawer<ImpostorGuiBlock>
    {
        public override float GetHeight(float width, TriValue<ImpostorGuiBlock> propertyValue, TriElement next)
        {
            return propertyValue.SmartValue.Height(width);
        }

        public override void OnGUI(Rect position, TriValue<ImpostorGuiBlock> propertyValue, TriElement next)
        {
            propertyValue.SmartValue.Draw(position);
        }
    }

    internal enum StudioChip
    {
        Idle,
        Ok,
        Warn,
        Error,
        Info,
    }

    internal static class StudioText
    {
        public const string AfterBake = "실제 베이크 후 표시";

        public static bool IsRadial(SilhouetteTopology topology) => topology == SilhouetteTopology.Radial16Fan;

        public static string Name(SilhouetteTopology topology)
        {
            FieldInfo field = typeof(SilhouetteTopology).GetField(topology.ToString());
            InspectorNameAttribute name = field?.GetCustomAttribute<InspectorNameAttribute>();
            return name != null ? name.displayName : topology.ToString();
        }

        private static int TopLevel => ImpostorLODPrefabBuilder.SliceLevels[0];

        public static int Pieces(SilhouetteTopology topology) => IsRadial(topology) ? 2 * TopLevel : TopLevel;

        public static int LodLevels => ImpostorLODPrefabBuilder.SliceLevels.Length;

        public static string Short(SilhouetteTopology topology) =>
            (IsRadial(topology) ? "팬 " : "스트립 ") + Pieces(topology);

        public static string LevelName(int level, SilhouetteTopology topology) =>
            IsRadial(topology) && level > 1 ? 2 * level + "-Fan" : level + "-Slice";

        public static string Chain(SilhouetteTopology topology) =>
            string.Join(" → ", ImpostorLODPrefabBuilder.SliceLevels.Select(level =>
                IsRadial(topology) && level > 1 ? 2 * level : level));

        public static string BoundsData(SilhouetteTopology topology) =>
            IsRadial(topology) ? "방사형 외곽선 (별도)" : "슬라이스 LUT 15행";

        public static void Counts(SilhouetteTopology topology, out int vertices, out int triangles)
        {
            Vector4[] layout;
            int[] indices;
            if (IsRadial(topology))
                ImpostorMeshGenerator.FanLayout(TopLevel, out layout, out indices);
            else
                ImpostorMeshGenerator.StripLayout(TopLevel, out layout, out indices);
            vertices = layout.Length;
            triangles = indices.Length / 3;
        }

        public static string Grid(float grid, float lowerAngle)
        {
            int g = Mathf.RoundToInt(grid);
            return lowerAngle > 1e-4f
                ? g + " x " + g + " (하부 " + lowerAngle.ToString("F0") + "°)"
                : g + " x " + g + " (상반구)";
        }

        public static void Phase(StudioPhase phase, out StudioChip chip, out string label)
        {
            switch (phase)
            {
                case StudioPhase.Failed: chip = StudioChip.Error; label = "실패"; return;
                case StudioPhase.Stale: chip = StudioChip.Warn; label = "재베이크 필요"; return;
                case StudioPhase.Pending: chip = StudioChip.Info; label = "재빌드 필요"; return;
                case StudioPhase.Baked: chip = StudioChip.Ok; label = "최신"; return;
                default: chip = StudioChip.Idle; label = "미베이크"; return;
            }
        }

        public static void Build(StudioBuildState state, out StudioChip chip, out string label)
        {
            switch (state)
            {
                case StudioBuildState.Synced: chip = StudioChip.Ok; label = "최신"; return;
                case StudioBuildState.Outdated: chip = StudioChip.Info; label = "재빌드 필요"; return;
                case StudioBuildState.Waiting: chip = StudioChip.Warn; label = "재베이크 대기"; return;
                default: chip = StudioChip.Idle; label = "미생성"; return;
            }
        }
    }

    internal static class StudioGui
    {
        public const float Line = 18f;
        public const float Gap = 2f;

        public static readonly Color StripColor = new Color32(0x5a, 0xb4, 0xff, 0xff);
        public static readonly Color FanColor = new Color32(0xff, 0x9f, 0x4a, 0xff);
        public static readonly Color CanvasColor = new Color32(0x21, 0x21, 0x21, 0xff);
        public static readonly Color DimText = new Color32(0xa8, 0xa8, 0xa8, 0xff);

        private static readonly Color[] ChipBack =
        {
            new Color32(0x3a, 0x3a, 0x3a, 0xff),
            new Color32(0x2d, 0x46, 0x34, 0xff),
            new Color32(0x4c, 0x3e, 0x22, 0xff),
            new Color32(0x4d, 0x2a, 0x28, 0xff),
            new Color32(0x2c, 0x35, 0x50, 0xff),
        };

        private static readonly Color[] ChipFore =
        {
            new Color32(0xa7, 0xa7, 0xa7, 0xff),
            new Color32(0x8f, 0xd6, 0xa0, 0xff),
            new Color32(0xf0, 0xc5, 0x64, 0xff),
            new Color32(0xf0, 0x8a, 0x80, 0xff),
            new Color32(0xa9, 0xb8, 0xf0, 0xff),
        };

        private static GUIStyle _chipStyle;
        private static GUIStyle _dimStyle;
        private static GUIStyle _dimRightStyle;
        private static GUIStyle _valueStyle;
        private static GUIStyle _wrapStyle;
        private static GUIStyle _centerStyle;
        private static GUIStyle _bandStyle;

        private static GUIStyle ChipStyle => _chipStyle ?? (_chipStyle = new GUIStyle(EditorStyles.miniLabel)
        {
            alignment = TextAnchor.MiddleLeft,
            padding = new RectOffset(14, 6, 0, 0),
        });

        public static GUIStyle Dim => _dimStyle ?? (_dimStyle = new GUIStyle(EditorStyles.miniLabel)
        {
            alignment = TextAnchor.MiddleLeft,
            clipping = TextClipping.Clip,
            normal = { textColor = DimText },
        });

        public static GUIStyle DimRight => _dimRightStyle ?? (_dimRightStyle = new GUIStyle(Dim)
        {
            alignment = TextAnchor.MiddleRight,
        });

        public static GUIStyle Value => _valueStyle ?? (_valueStyle = new GUIStyle(EditorStyles.miniLabel)
        {
            alignment = TextAnchor.MiddleRight,
            clipping = TextClipping.Clip,
        });

        public static GUIStyle Wrap => _wrapStyle ?? (_wrapStyle = new GUIStyle(Dim)
        {
            wordWrap = true,
        });

        public static GUIStyle Center => _centerStyle ?? (_centerStyle = new GUIStyle(Dim)
        {
            alignment = TextAnchor.MiddleCenter,
            wordWrap = true,
        });

        public static GUIStyle Band => _bandStyle ?? (_bandStyle = new GUIStyle(EditorStyles.miniLabel)
        {
            alignment = TextAnchor.MiddleLeft,
            clipping = TextClipping.Clip,
            padding = new RectOffset(3, 1, 0, 0),
            normal = { textColor = new Color(0.94f, 0.94f, 0.94f) },
        });

        public static float ChipWidth(string label) => ChipStyle.CalcSize(new GUIContent(label)).x;

        public static void Chip(Rect rect, StudioChip chip, string label)
        {
            if (Event.current.type != EventType.Repaint)
                return;

            rect.width = Mathf.Min(rect.width, ChipWidth(label));
            rect.height = Mathf.Min(rect.height, 16f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, ChipBack[(int)chip], 0f, 8f);
            var dot = new Rect(rect.x + 6f, rect.center.y - 3f, 6f, 6f);
            GUI.DrawTexture(dot, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, ChipFore[(int)chip], 0f, 3f);
            ChipStyle.normal.textColor = ChipFore[(int)chip];
            GUI.Label(rect, label, ChipStyle);
        }

        public static float Message(Rect area, float y, string text, TriMessageType type, bool draw)
        {
            var element = new TriInfoBoxElement(text, type);
            float height = element.GetHeight(area.width);
            if (draw)
                element.OnGUI(new Rect(area.x, y, area.width, height));
            return height + Gap;
        }

        public static void KeyValue(Rect rect, string key, string value)
        {
            float keyWidth = Dim.CalcSize(new GUIContent(key)).x;
            GUI.Label(rect, key, Dim);
            GUI.Label(new Rect(rect.x + keyWidth, rect.y, rect.width - keyWidth, rect.height), value, Value);
        }

        public static void Frame(Rect rect, Color color, float thickness)
        {
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, thickness), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, thickness, rect.height), color);
            EditorGUI.DrawRect(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), color);
        }
    }
}
