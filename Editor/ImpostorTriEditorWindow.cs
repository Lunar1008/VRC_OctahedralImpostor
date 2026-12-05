using System;
using System.Collections.Generic;
using TriInspector;
using UnityEditor;
using UnityEngine;

[assembly: RegisterTriAttributeDrawer(typeof(ImpostorSystem.Editor.ImpostorMethodTooltipDrawer),
    TriDrawerOrder.Decorator)]
[assembly: RegisterTriTypeProcessor(typeof(ImpostorSystem.Editor.ImpostorWindowStateProcessor), 5)]

namespace ImpostorSystem.Editor
{
    [HideMonoScript]
    public abstract class ImpostorTriEditorWindow : EditorWindow
    {
        private const float MinContentWidth = 120f;
        private const float FallbackScrollBarWidth = 16f;

        private GUIStyle _contentStyle;
        private float _lastContentWidth = -1f;

        protected SerializedObject _serializedObject;
        protected TriPropertyTreeForSerializedObject _propertyTree;
        protected Vector2 _scrollPosition;

        protected virtual void OnEnable()
        {
            EnsurePropertyTree();
        }

        protected virtual void OnDisable()
        {
            _propertyTree?.Dispose();
            _propertyTree = null;

            _serializedObject?.Dispose();
            _serializedObject = null;
        }

        private void EnsurePropertyTree()
        {
            if (_serializedObject == null)
            {
                _serializedObject = new SerializedObject(this);
            }

            if (_propertyTree == null)
            {
                _propertyTree = new TriPropertyTreeForSerializedObject(_serializedObject);
            }
        }

        protected virtual void OnGUI()
        {
            EnsurePropertyTree();

            if (_contentStyle == null)
            {
                _contentStyle = new GUIStyle
                {
                    padding = new RectOffset(8, 8, 6, 8),
                };
            }

            GUIStyle vScrollStyle = GUI.skin.verticalScrollbar;
            float scrollBarReserve = vScrollStyle != null
                ? vScrollStyle.fixedWidth + vScrollStyle.margin.left
                : 0f;
            if (scrollBarReserve <= 0f)
            {
                scrollBarReserve = FallbackScrollBarWidth;
            }

            float scrollViewPadding = GUI.skin.scrollView != null
                ? GUI.skin.scrollView.padding.horizontal
                : 0f;
            float targetWidth = Mathf.Max(MinContentWidth,
                Mathf.Floor(position.width - scrollBarReserve - scrollViewPadding - 1f));

            // GUIStyle.fixedWidth overrides children's minWidth in GUILayoutGroup.CalcWidth, breaking
            // the feedback loop where TriPropertyTree.Draw reserves last frame's _cachedOuterRect.width.
            _contentStyle.fixedWidth = targetWidth;

            _scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition);
            GUILayout.BeginVertical(_contentStyle);

            _serializedObject.UpdateIfRequiredOrScript();

            _propertyTree.Update();
            _propertyTree.RunValidationIfRequired();

            EditorGUIUtility.hierarchyMode = false;

            _propertyTree.Draw();

            if (_serializedObject.ApplyModifiedProperties())
            {
                _propertyTree.RequestValidation();
            }

            bool widthChanged = Event.current.type == EventType.Repaint &&
                                !Mathf.Approximately(_lastContentWidth, targetWidth);
            if (widthChanged)
            {
                _lastContentWidth = targetWidth;
            }

            if (_propertyTree.RepaintRequired || widthChanged)
            {
                Repaint();
            }

            OnAfterTriGUI();

            GUILayout.EndVertical();
            EditorGUILayout.EndScrollView();
        }

        protected virtual void OnAfterTriGUI()
        {
        }

        protected void RequestTriValidation()
        {
            _propertyTree?.RequestValidation();
            Repaint();
        }
    }

    // Tri collects serialized fields up the hierarchy, so EditorWindow's own window state would be drawn as settings.
    internal sealed class ImpostorWindowStateProcessor : TriTypeProcessor
    {
        public override void ProcessType(Type type, List<TriPropertyDefinition> properties)
        {
            if (typeof(ImpostorTriEditorWindow).IsAssignableFrom(type))
                properties.RemoveAll(property => !typeof(ImpostorTriEditorWindow).IsAssignableFrom(property.OwnerType));
        }
    }

    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Field | AttributeTargets.Property)]
    public sealed class ImpostorMethodTooltipAttribute : Attribute
    {
        public ImpostorMethodTooltipAttribute(string tooltip)
        {
            Tooltip = tooltip;
        }

        public string Tooltip { get; }
    }

    public class ImpostorMethodTooltipDrawer : TriAttributeDrawer<ImpostorMethodTooltipAttribute>
    {
        public override void OnGUI(Rect position, TriProperty property, TriElement next)
        {
            next.OnGUI(position);

            string tooltip = Attribute.Tooltip;
            if (string.IsNullOrEmpty(tooltip))
            {
                return;
            }

            // Drawn after the control and with GUIStyle.none so the button keeps its clicks
            // while Unity registers GUI.tooltip for the hovered rect.
            GUI.Label(position, new GUIContent(string.Empty, tooltip), GUIStyle.none);
        }
    }
}
