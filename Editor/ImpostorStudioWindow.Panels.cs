using System.Collections.Generic;
using System.Linq;
using ImpostorSystem.EditorTools;
using TriInspector;
using UnityEditor;
using UnityEngine;

namespace ImpostorSystem.Editor
{
    public partial class ImpostorStudioWindow
    {
        private const float SpeciesHeadHeight = 16f;
        private const float SpeciesRowHeight = 22f;
        private const float TopologyColumn = 88f;
        private const float StateColumn = 92f;
        private const float MaxCanvas = 176f;
        private const float ColumnGap = 6f;
        private const float ButtonHeight = 20f;

        private static readonly Color SelectedRowColor = new Color32(0x2c, 0x5d, 0x87, 0xff);
        private static readonly Color OddRowColor = new Color(1f, 1f, 1f, 0.035f);
        private static readonly Color HeaderRowColor = new Color(0f, 0f, 0f, 0.15f);

        private static readonly Color[] LodBandColors =
        {
            new Color32(0x4a, 0x6a, 0x2f, 0xff),
            new Color32(0x3d, 0x6b, 0x6a, 0xff),
            new Color32(0x2f, 0x5f, 0x86, 0xff),
            new Color32(0x3d, 0x56, 0x90, 0xff),
            new Color32(0x56, 0x50, 0x8c, 0xff),
            new Color32(0x6a, 0x4d, 0x72, 0xff),
            new Color32(0x4d, 0x4d, 0x4d, 0xff),
            new Color32(0x6b, 0x2e, 0x2e, 0xff),
        };

        private static readonly SilhouetteTopology[] Topologies =
        {
            SilhouetteTopology.Horizontal8Slice,
            SilhouetteTopology.Radial16Fan,
        };

        private static Vector3 TileToGui(Rect canvas, Vector2 uv) =>
            new Vector3(canvas.x + uv.x * canvas.width, canvas.yMax - uv.y * canvas.height, 0f);

        private static bool IsRepaint => Event.current.type == EventType.Repaint;

        // --- Bake tab: species list, topology comparison and notes ---

        private float LayoutSpeciesPanel(Rect area, bool draw)
        {
            float y = area.y;
            if (species.Count == 0)
            {
                y += StudioGui.Message(area, y, "상단 '대상 에셋'에서 원본 프리팹을 지정하면 종이 여기에 추가됩니다.", TriMessageType.Info, draw);
            }
            else
            {
                if (draw)
                    DrawSpeciesHeader(new Rect(area.x, y, area.width, SpeciesHeadHeight));
                y += SpeciesHeadHeight;
                for (int index = 0; index < species.Count; index++)
                {
                    if (draw)
                        DrawSpeciesRow(new Rect(area.x, y, area.width, SpeciesRowHeight), species[index], index);
                    y += SpeciesRowHeight;
                }

                y += ColumnGap;
            }

            y = LayoutTopologyPreview(area, y, draw);
            y = LayoutSpeciesNotes(area, y, draw);
            return y - area.y;
        }

        private static Rect SpeciesColumn(Rect row, int column)
        {
            float stateX = row.xMax - StateColumn;
            float topologyX = stateX - TopologyColumn - ColumnGap;
            switch (column)
            {
                case 0: return new Rect(row.x + 4f, row.y, topologyX - row.x - 8f, row.height);
                case 1: return new Rect(topologyX, row.y, TopologyColumn, row.height);
                default: return new Rect(stateX, row.y, StateColumn - 2f, row.height);
            }
        }

        private static void DrawSpeciesHeader(Rect rect)
        {
            if (IsRepaint)
                EditorGUI.DrawRect(rect, HeaderRowColor);
            GUI.Label(SpeciesColumn(rect, 0), "종 (원본 프리팹)", StudioGui.Dim);
            GUI.Label(SpeciesColumn(rect, 1), "토폴로지", StudioGui.Dim);
            GUI.Label(SpeciesColumn(rect, 2), "상태", StudioGui.Dim);
        }

        private void DrawSpeciesRow(Rect row, SpeciesView view, int index)
        {
            bool selected = view.prefab == targetPrefab;
            if (IsRepaint && (selected || index % 2 == 1))
                EditorGUI.DrawRect(row, selected ? SelectedRowColor : OddRowColor);

            Rect name = SpeciesColumn(row, 0);
            var legacy = new GUIContent("레거시", "토폴로지 기록이 없는 이전 베이크입니다.");
            float legacyWidth = view.legacy ? StudioGui.Dim.CalcSize(legacy).x + 4f : 0f;
            // Baked species come back from the output folder, so only unbaked entries can leave the list.
            bool removable = !selected && !ImpostorMaterialContract.IsValid(view.material);
            var remove = new GUIContent("제외", "목록에서 뺍니다. 프리팹은 삭제되지 않습니다.");
            float removeWidth = removable ? EditorStyles.miniButton.CalcSize(remove).x : 0f;
            var nameRect = new Rect(name.x, name.y + 2f, name.width - legacyWidth - removeWidth, name.height - 4f);
            Vector2 iconSize = EditorGUIUtility.GetIconSize();
            EditorGUIUtility.SetIconSize(new Vector2(14f, 14f));
            bool clicked = GUI.Button(nameRect,
                new GUIContent(view.prefab.name, AssetPreview.GetMiniThumbnail(view.prefab), "이 종을 대상으로 선택합니다."),
                EditorStyles.label);
            EditorGUIUtility.SetIconSize(iconSize);
            if (view.legacy)
                GUI.Label(new Rect(nameRect.xMax + 4f, name.y, legacyWidth, name.height), legacy, StudioGui.Dim);
            bool removed = removable && GUI.Button(
                new Rect(name.xMax - removeWidth, name.y + 3f, removeWidth, 16f), remove, EditorStyles.miniButton);

            Rect toggles = SpeciesColumn(row, 1);
            toggles.y += 3f;
            toggles.height = 16f;
            float half = toggles.width / 2f;
            DrawTopologyToggle(new Rect(toggles.x, toggles.y, half, toggles.height), view, Topologies[0], EditorStyles.miniButtonLeft);
            DrawTopologyToggle(new Rect(toggles.x + half, toggles.y, half, toggles.height), view, Topologies[1], EditorStyles.miniButtonRight);

            StudioText.Phase(view.state.Phase, out StudioChip chip, out string label);
            Rect state = SpeciesColumn(row, 2);
            StudioGui.Chip(new Rect(state.x, state.y + 3f, state.width, 16f), chip, label);

            if (clicked)
                SelectSpecies(view.prefab);
            else if (removed)
                RemoveSpecies(view.prefab);
        }

        private void DrawTopologyToggle(Rect rect, SpeciesView view, SilhouetteTopology topology, GUIStyle style)
        {
            bool on = view.topology == topology;
            bool radial = StudioText.IsRadial(topology);
            var content = new GUIContent(StudioText.Pieces(topology).ToString(),
                StudioText.Name(topology) + (radial ? " (대안)" : " (기본)"));
            Color background = GUI.backgroundColor;
            if (on)
                GUI.backgroundColor = radial ? StudioGui.FanColor : StudioGui.StripColor;
            bool pressed = GUI.Toggle(rect, on, content, style) && !on;
            GUI.backgroundColor = background;
            if (!pressed)
                return;

            SelectSpecies(view.prefab);
            SetTopology(topology);
        }

        private float LayoutTopologyPreview(Rect area, float y, bool draw)
        {
            ImpostorTopologyPreview preview = topologyPreview;
            int view = preview != null ? preview.FindView(previewElevation, previewAzimuth) : 0;
            float columnWidth = (area.width - ColumnGap) / 2f;
            float canvas = Mathf.Min(columnWidth, MaxCanvas);
            int facts = preview != null ? 4 : 3;
            float columnHeight = StudioGui.Line + StudioGui.Gap + canvas + StudioGui.Gap + facts * StudioGui.Line;
            if (draw)
            {
                for (int column = 0; column < Topologies.Length; column++)
                {
                    var rect = new Rect(area.x + column * (columnWidth + ColumnGap), y, columnWidth, columnHeight);
                    DrawTopologyColumn(rect, canvas, Topologies[column], preview, view);
                }
            }

            y += columnHeight + StudioGui.Gap;

            if (preview != null)
            {
                var line = new Rect(area.x, y, area.width, StudioGui.Line);
                float minElevation = -preview.lowerAngle;
                if (draw)
                {
                    previewElevation = EditorGUI.Slider(line,
                        new GUIContent("고도 (°)", "미리볼 시점의 고도입니다."),
                        Mathf.Clamp(previewElevation, minElevation, 90f), minElevation, 90f);
                }

                line.y += StudioGui.Line + StudioGui.Gap;
                if (draw)
                {
                    previewAzimuth = EditorGUI.Slider(line,
                        new GUIContent("방위 (°)", "미리볼 시점의 방위입니다."), previewAzimuth, 0f, 359f);
                }

                line.y += StudioGui.Line + StudioGui.Gap;
                if (draw)
                {
                    previewWire = EditorGUI.ToggleLeft(new Rect(line.x, line.y, line.width / 2f, line.height),
                        new GUIContent("와이어·정점", "삼각형 경계와 정점을 표시합니다."), previewWire);
                    GUI.Label(line, "시점 " + (view + 1) + " / " + preview.ViewCount, StudioGui.DimRight);
                }

                y = line.yMax + StudioGui.Gap;
            }

            if (draw)
                StudioGui.KeyValue(new Rect(area.x, y, area.width, StudioGui.Line), "베이크 결과", BakedSummary());
            return y + StudioGui.Line + StudioGui.Gap;
        }

        private string BakedSummary()
        {
            if (!HasValidImpostorMaterial)
                return "—";

            int grid = Mathf.RoundToInt(impostorBaseMaterial.GetFloat("_GridSize"));
            return StudioText.Short(ImpostorMaterialContract.GetBakedTopology(impostorBaseMaterial)) + " · " + grid + "×" + grid;
        }

        private void DrawTopologyColumn(Rect rect, float canvas, SilhouetteTopology topology, ImpostorTopologyPreview preview, int view)
        {
            bool selected = bakeSettings.topology == topology;
            bool radial = StudioText.IsRadial(topology);
            Color accent = radial ? StudioGui.FanColor : StudioGui.StripColor;

            var head = new Rect(rect.x, rect.y, rect.width, StudioGui.Line);
            GUI.Label(head, StudioText.Name(topology), EditorStyles.boldLabel);
            GUI.Label(head, (radial ? "대안" : "기본") + (selected ? " · 선택" : string.Empty), StudioGui.DimRight);

            var canvasRect = new Rect(rect.x + (rect.width - canvas) / 2f, head.yMax + StudioGui.Gap, canvas, canvas);
            bool available = preview != null && (!radial || preview.HasFan);
            bool needsStripRebake = preview != null && radial && !preview.paddingRecorded;
            if (available)
            {
                DrawTopologyCanvas(canvasRect, preview, view, topology);
            }
            else
            {
                if (IsRepaint)
                    EditorGUI.DrawRect(canvasRect, StudioGui.CanvasColor);
                GUI.Label(canvasRect, needsStripRebake ? "스트립으로 다시 베이크하면\n팬과 비교할 수 있습니다." : StudioText.AfterBake,
                    StudioGui.Center);
            }

            if (selected && IsRepaint)
                StudioGui.Frame(canvasRect, accent, 2f);

            if (!selected)
            {
                var click = new Rect(rect.x, rect.y, rect.width, canvasRect.yMax - rect.y);
                EditorGUIUtility.AddCursorRect(click, MouseCursor.Link);
                if (GUI.Button(click, new GUIContent(string.Empty, StudioText.Name(topology) + "(으)로 바꿉니다."), GUIStyle.none))
                    SetTopology(topology);
            }

            StudioText.Counts(topology, out int vertices, out int triangles);
            var line = new Rect(rect.x, canvasRect.yMax + StudioGui.Gap, rect.width, StudioGui.Line);
            StudioGui.KeyValue(line, "정점 · 삼각형", vertices + " · " + triangles);
            if (preview != null)
            {
                line.y += StudioGui.Line;
                string coverage = !available
                    ? (needsStripRebake ? "—" : StudioText.AfterBake)
                    : (radial
                        ? ImpostorTopologyPreview.FanCoverage(preview.Fan(view))
                        : ImpostorTopologyPreview.StripCoverage(preview.Strips(view))).ToString("P1");
                StudioGui.KeyValue(line, "덮는 면적", coverage);
            }

            line.y += StudioGui.Line;
            StudioGui.KeyValue(line, "바운즈 데이터", StudioText.BoundsData(topology));
            line.y += StudioGui.Line;
            StudioGui.KeyValue(line, "LOD 체인", StudioText.Chain(topology));
        }

        private void DrawTopologyCanvas(Rect canvas, ImpostorTopologyPreview preview, int view, SilhouetteTopology topology)
        {
            if (!IsRepaint)
                return;

            EditorGUI.DrawRect(canvas, StudioGui.CanvasColor);
            if (preview.albedo != null)
                GUI.DrawTextureWithTexCoords(canvas, preview.albedo, preview.TileUv(view), true);

            bool radial = StudioText.IsRadial(topology);
            Color accent = radial ? StudioGui.FanColor : StudioGui.StripColor;
            Color fillA = new Color(accent.r, accent.g, accent.b, 0.24f);
            Color fillB = new Color(accent.r, accent.g, accent.b, 0.13f);
            Color vertex = Color.Lerp(accent, Color.white, 0.7f);
            Color handles = Handles.color;

            if (radial)
            {
                Vector2[] rim = preview.Fan(view);
                Vector3 center = TileToGui(canvas, new Vector2(0.5f, 0.5f));
                var points = new Vector3[rim.Length];
                for (int index = 0; index < rim.Length; index++)
                    points[index] = TileToGui(canvas, new Vector2(0.5f + 0.5f * rim[index].x, 0.5f + 0.5f * rim[index].y));

                for (int index = 0; index < points.Length; index++)
                {
                    Vector3 next = points[(index + 1) % points.Length];
                    Handles.color = index % 2 == 0 ? fillA : fillB;
                    Handles.DrawAAConvexPolygon(center, points[index], next);
                    Handles.color = accent;
                    Handles.DrawAAPolyLine(1.5f, center, points[index], next);
                }

                if (previewWire)
                {
                    Dot(center, vertex);
                    foreach (Vector3 point in points)
                        Dot(point, vertex);
                }
            }
            else
            {
                Rect?[] strips = preview.Strips(view);
                for (int index = 0; index < strips.Length; index++)
                {
                    if (!strips[index].HasValue)
                        continue;

                    Rect strip = strips[index].Value;
                    Vector3 bottomLeft = TileToGui(canvas, new Vector2(strip.xMin, strip.yMin));
                    Vector3 bottomRight = TileToGui(canvas, new Vector2(strip.xMax, strip.yMin));
                    Vector3 topLeft = TileToGui(canvas, new Vector2(strip.xMin, strip.yMax));
                    Vector3 topRight = TileToGui(canvas, new Vector2(strip.xMax, strip.yMax));
                    Handles.DrawSolidRectangleWithOutline(new[] { topLeft, topRight, bottomRight, bottomLeft },
                        index % 2 == 0 ? fillA : fillB, accent);
                    if (previewWire)
                    {
                        Handles.color = vertex;
                        Handles.DrawAAPolyLine(1f, bottomRight, topLeft);
                        Dot(bottomLeft, vertex);
                        Dot(bottomRight, vertex);
                        Dot(topLeft, vertex);
                        Dot(topRight, vertex);
                    }
                }
            }

            Handles.color = handles;
            Vector2 middle = canvas.center;
            var cross = new Color(1f, 1f, 1f, 0.7f);
            EditorGUI.DrawRect(new Rect(middle.x - 4f, middle.y - 0.5f, 8f, 1f), cross);
            EditorGUI.DrawRect(new Rect(middle.x - 0.5f, middle.y - 4f, 1f, 8f), cross);
        }

        private static void Dot(Vector3 point, Color color)
        {
            EditorGUI.DrawRect(new Rect(point.x - 1.5f, point.y - 1.5f, 3f, 3f), color);
        }

        private float LayoutSpeciesNotes(Rect area, float y, bool draw)
        {
            SpeciesView view = SelectedSpecies;
            if (view == null)
                return y;

            if (view.legacy)
            {
                y += StudioGui.Message(area, y,
                    "레거시 8-Slice · 토폴로지 기록이 없어 가로 8 스트립으로 처리합니다. 기존 프리팹·청크는 그대로 동작합니다.",
                    TriMessageType.Info, draw);
            }

            StudioSpeciesState state = view.state;
            if (state.Phase == StudioPhase.Stale)
                y += StudioGui.Message(area, y, StaleMessage(state), TriMessageType.Warning, draw);
            else if (state.Phase == StudioPhase.Pending)
                y += StudioGui.Message(area, y, PendingMessage(state), TriMessageType.Info, draw);
            return y;
        }

        private string StaleMessage(StudioSpeciesState state)
        {
            var reasons = new List<string>();
            if (state.topologyChanged)
            {
                reasons.Add("토폴로지 " + StudioText.Short(ImpostorMaterialContract.GetBakedTopology(impostorBaseMaterial)) +
                            " → " + StudioText.Short(bakeSettings.topology));
            }

            if (state.gridChanged)
            {
                int from = Mathf.RoundToInt(impostorBaseMaterial.GetFloat("_GridSize"));
                int to = bakeSettings.GridCount;
                reasons.Add("격자 " + from + "×" + from + " → " + to + "×" + to);
            }

            if (state.lowerChanged)
                reasons.Add("하부 시점 설정");

            return "재베이크 필요 · " + string.Join(", ", reasons) + ". 재베이크 전까지 기존 결과·LOD·청크가 유지됩니다.";
        }

        private static string PendingMessage(StudioSpeciesState state)
        {
            bool lod = state.lod == StudioBuildState.Outdated;
            bool chunk = state.chunk == StudioBuildState.Outdated;
            string subject = lod && chunk ? "LOD 메시·머티리얼과 씬 청크가" : lod ? "LOD 메시·머티리얼이" : "씬 청크가";
            string tabs = lod && chunk ? "2·3번 탭에서" : lod ? "2번 탭에서" : "3번 탭에서";
            return "재빌드 필요 · " + subject + " 현재 베이크와 다릅니다. " + tabs + " 다시 만드세요.";
        }

        // --- Bake tab: rebuild state below the results ---

        private float LayoutRebuildPanel(Rect area, bool draw)
        {
            float y = area.y;
            bool stale = currentState.bake == StudioBakeState.Stale;
            y = RebuildRow(area, y, draw, "베이크", "아틀라스·결과 머티리얼",
                stale ? StudioChip.Warn : StudioChip.Ok, stale ? "재베이크 필요" : "최신");

            StudioText.Build(currentState.lod, out StudioChip chip, out string label);
            y = RebuildRow(area, y, draw, "LOD 프리팹", "LOD 메시·머티리얼 " + StudioText.LodLevels + "단계", chip, label);

            StudioText.Build(currentState.chunk, out chip, out label);
            y = RebuildRow(area, y, draw, "씬 청크", "청크 메시·머티리얼", chip, label);

            var foot = new GUIContent("토폴로지가 바뀌면 메시 구성이 달라지므로 머티리얼만 갱신할 수 없습니다.");
            float footHeight = StudioGui.Wrap.CalcHeight(foot, area.width);
            if (draw)
                GUI.Label(new Rect(area.x, y, area.width, footHeight), foot, StudioGui.Wrap);
            y += footHeight + StudioGui.Gap;

            if (draw)
            {
                float half = (area.width - 4f) / 2f;
                using (new EditorGUI.DisabledScope(currentState.lod != StudioBuildState.Outdated))
                {
                    if (GUI.Button(new Rect(area.x, y, half, ButtonHeight),
                            new GUIContent("2. LOD 프리팹에서 빌드", "LOD 프리팹 탭으로 이동합니다.")))
                    {
                        ShowTab(StudioWorkflowTab.LodPrefab);
                    }
                }

                using (new EditorGUI.DisabledScope(currentState.chunk != StudioBuildState.Outdated))
                {
                    if (GUI.Button(new Rect(area.x + half + 4f, y, half, ButtonHeight),
                            new GUIContent("3. 청크 병합에서 재병합", "청크 병합 탭으로 이동합니다.")))
                    {
                        ShowTab(StudioWorkflowTab.ChunkMerge);
                    }
                }
            }

            y += ButtonHeight;
            return y - area.y;
        }

        private static float RebuildRow(Rect area, float y, bool draw, string title, string detail, StudioChip chip, string label)
        {
            const float rowHeight = 20f;
            if (draw)
            {
                var row = new Rect(area.x, y, area.width, rowHeight);
                if (IsRepaint)
                    EditorGUI.DrawRect(new Rect(row.x, row.yMax - 1f, row.width, 1f), HeaderRowColor);
                float chipWidth = StudioGui.ChipWidth(label);
                var titleContent = new GUIContent(title);
                float titleWidth = EditorStyles.label.CalcSize(titleContent).x;
                GUI.Label(new Rect(row.x, row.y, titleWidth, row.height), titleContent);
                GUI.Label(new Rect(row.x + titleWidth + 2f, row.y, row.width - titleWidth - chipWidth - 8f, row.height),
                    "· " + detail, StudioGui.Dim);
                StudioGui.Chip(new Rect(row.xMax - chipWidth, row.y + 2f, chipWidth, 16f), chip, label);
            }

            return y + rowHeight;
        }

        // --- LOD tab ---

        private float LayoutLodBand(Rect area, bool draw)
        {
            const float bandHeight = 22f;
            const float axisHeight = 14f;
            float y = area.y + StudioGui.Gap;
            if (draw)
                DrawLodBand(new Rect(area.x, y, area.width, bandHeight), BuiltTopology);
            y += bandHeight + 1f;

            if (draw)
            {
                var axis = new Rect(area.x, y, area.width, axisHeight);
                GUI.Label(axis, "100%", StudioGui.Dim);
                GUI.Label(axis, "화면 높이 (√ 스케일)", StudioGui.Center);
                GUI.Label(axis, "0%", StudioGui.DimRight);
            }

            y += axisHeight + StudioGui.Gap;

            return y - area.y;
        }

        private void DrawLodBand(Rect rect, SilhouetteTopology topology)
        {
            LODBuildSettings lod = lodSettings;
            var segments = new List<(string name, float from, float to)> { ("LOD0 3D", 1f, lod.lod0ScreenHeight) };
            float impostorFrom = lod.lod0ScreenHeight;
            if (lod.keepSourceLod1)
            {
                segments.Add(("원본 LOD1", lod.lod0ScreenHeight, lod.sourceLod1ScreenHeight));
                impostorFrom = lod.sourceLod1ScreenHeight;
            }

            int[] levels = ImpostorLODPrefabBuilder.SliceLevels;
            float[] ends = { lod.slice8ScreenHeight, lod.slice4ScreenHeight, lod.slice2ScreenHeight, lod.slice1CullScreenHeight };
            for (int index = 0; index < levels.Length; index++)
            {
                segments.Add((StudioText.LevelName(levels[index], topology), impostorFrom, ends[index]));
                impostorFrom = ends[index];
            }

            segments.Add(("빈 LOD", lod.slice1CullScreenHeight, lod.cullScreenHeight));
            segments.Add(("컬링", lod.cullScreenHeight, 0f));

            float[] widths = segments
                .Select(segment => Mathf.Max(0f, Mathf.Sqrt(Mathf.Max(0f, segment.from)) - Mathf.Sqrt(Mathf.Max(0f, segment.to))))
                .ToArray();
            float total = widths.Sum();
            if (total <= 0f)
                return;

            float x = rect.x;
            for (int index = 0; index < segments.Count; index++)
            {
                var cell = new Rect(x, rect.y, rect.width * widths[index] / total, rect.height);
                x = cell.xMax;
                (string name, float from, float to) = segments[index];
                if (IsRepaint)
                    EditorGUI.DrawRect(cell, LodBandColors[Mathf.Min(index, LodBandColors.Length - 1)]);
                string tooltip = name + " · " + from.ToString("P1") + " → " + to.ToString("P1");
                bool fits = StudioGui.Band.CalcSize(new GUIContent(name)).x <= cell.width;
                GUI.Label(cell, new GUIContent(fits ? name : string.Empty, tooltip), StudioGui.Band);
            }
        }

        private float LayoutLodState(Rect area, bool draw)
        {
            float y = area.y;
            StudioText.Build(currentState.lod, out StudioChip chip, out string label);
            if (draw)
            {
                var row = new Rect(area.x, y, area.width, StudioGui.Line);
                Rect field = EditorGUI.PrefixLabel(row,
                    new GUIContent("LOD 메시·머티리얼", "출력 경로의 LOD 프리팹이 현재 베이크와 맞는지 표시합니다."));
                float chipWidth = StudioGui.ChipWidth(label);
                StudioGui.Chip(new Rect(field.x, row.y + 1f, chipWidth, 16f), chip, label);
                GUI.Label(new Rect(field.x + chipWidth + 6f, row.y, Mathf.Max(0f, field.width - chipWidth - 6f), row.height),
                    StudioText.Short(BuiltTopology) + " · " + StudioText.LodLevels + "단계", StudioGui.Dim);
            }

            y += StudioGui.Line + StudioGui.Gap;
            if (currentState.lod == StudioBuildState.Outdated)
            {
                y += StudioGui.Message(area, y,
                    "기존 LOD 메시·머티리얼이 현재 베이크와 맞지 않습니다. 빌드하면 " + StudioText.LodLevels + "단계를 새로 만들고 프리팹을 갱신합니다.",
                    TriMessageType.Warning, draw);
            }
            else if (currentState.lod == StudioBuildState.Waiting)
            {
                y += StudioGui.Message(area, y, "베이크가 최신이 아닙니다. '1. 베이크' 탭에서 다시 베이크한 뒤 빌드하세요.",
                    TriMessageType.Warning, draw);
            }

            return y - area.y;
        }

        // --- Chunk tab ---

        private float LayoutChunkState(Rect area, bool draw)
        {
            float y = area.y + 4f;
            StudioText.Counts(BuiltTopology, out int vertices, out _);
            if (draw)
            {
                EditorGUI.LabelField(new Rect(area.x, y, area.width, StudioGui.Line),
                    new GUIContent("청크 토폴로지", "병합하면 이 방식으로 청크 메시를 만듭니다."),
                    new GUIContent(StudioText.Name(BuiltTopology) + " · 트리당 " + vertices + "정점"));
            }

            y += StudioGui.Line + StudioGui.Gap;
            StudioText.Build(currentState.chunk, out StudioChip chip, out string label);
            if (draw)
            {
                var row = new Rect(area.x, y, area.width, StudioGui.Line);
                Rect field = EditorGUI.PrefixLabel(row,
                    new GUIContent("씬 청크 메시·머티리얼", "씬에 병합된 청크가 현재 베이크와 맞는지 표시합니다."));
                StudioGui.Chip(new Rect(field.x, row.y + 1f, field.width, 16f), chip, label);
            }

            y += StudioGui.Line + StudioGui.Gap;
            if (currentState.chunk == StudioBuildState.Outdated)
            {
                y += StudioGui.Message(area, y,
                    "씬의 기존 청크가 현재 베이크와 맞지 않습니다. 병합을 다시 실행해 청크 메시·머티리얼을 새로 만드세요.",
                    TriMessageType.Warning, draw);
            }
            else if (currentState.chunk == StudioBuildState.Waiting)
            {
                y += StudioGui.Message(area, y, "베이크가 최신이 아닙니다. '1. 베이크' 탭에서 다시 베이크한 뒤 병합하세요.",
                    TriMessageType.Warning, draw);
            }

            return y - area.y;
        }
    }
}
