using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.GauntletUI.BaseTypes;
using TaleWorlds.GauntletUI.Data;

namespace HeroPlanner.UI.Anchoring
{
    internal readonly struct AnchorRect : IEquatable<AnchorRect>
    {
        public AnchorRect(float x, float y, float width, float height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }

        public float X { get; }

        public float Y { get; }

        public float Width { get; }

        public float Height { get; }

        public bool IsValid => Width > 1f && Height > 1f;

        public float Right => X + Width;

        public float Bottom => Y + Height;

        public bool Equals(AnchorRect other)
        {
            return Math.Abs(X - other.X) < 0.25f &&
                   Math.Abs(Y - other.Y) < 0.25f &&
                   Math.Abs(Width - other.Width) < 0.25f &&
                   Math.Abs(Height - other.Height) < 0.25f;
        }

        public override bool Equals(object obj)
        {
            return obj is AnchorRect other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = ((int)Math.Round(X)).GetHashCode();
                hash = (hash * 397) ^ ((int)Math.Round(Y)).GetHashCode();
                hash = (hash * 397) ^ ((int)Math.Round(Width)).GetHashCode();
                hash = (hash * 397) ^ ((int)Math.Round(Height)).GetHashCode();
                return hash;
            }
        }
    }

    internal sealed class CharacterDeveloperAnchorSnapshot
    {
        public AnchorRect? TopPanelParentRect { get; set; }

        public AnchorRect? NextCharacterButtonRect { get; set; }

        public AnchorRect? DropdownParentRect { get; set; }

        public AnchorRect? AddFocusContainerRect { get; set; }

        public AnchorRect? PerkSelectionBarRect { get; set; }

        public float LogicalViewportWidth { get; set; }

        public float LogicalViewportHeight { get; set; }
    }

    /// <summary>
    /// Inspects the live compiled (or uncompiled) GauntletUI widget tree of vanilla CharacterDeveloper
    /// without editing any vanilla XML files, extracting structural anchors for button placement and
    /// shared ViewModel lookup utilities.
    /// </summary>
    internal sealed class CharacterDeveloperWidgetInspector
    {
        private static readonly ConcurrentDictionary<Type, FieldInfo> DatasourceRootFieldCache =
            new ConcurrentDictionary<Type, FieldInfo>();

        private readonly Stack<Widget> _walkStack = new Stack<Widget>(256);

        public CharacterDeveloperAnchorSnapshot Capture(
            GauntletLayer vanillaLayer,
            GauntletLayer overlayLayer)
        {
            var snapshot = new CharacterDeveloperAnchorSnapshot();
            if (vanillaLayer == null)
            {
                return snapshot;
            }

            var movieIdentifier = vanillaLayer.GetMovieIdentifier("CharacterDeveloper");
            Widget root = movieIdentifier?.Movie?.RootWidget;
            if (root == null)
            {
                return snapshot;
            }

            float scale = ResolveScale(overlayLayer, vanillaLayer);
            float invScale = 1f / scale;

            var rootSize = root.Size;
            snapshot.LogicalViewportWidth = rootSize.X > 1f ? rootSize.X * invScale : 1920f;
            snapshot.LogicalViewportHeight = rootSize.Y > 1f ? rootSize.Y * invScale : 1080f;

            _walkStack.Clear();
            _walkStack.Push(root);

            while (_walkStack.Count > 0)
            {
                Widget current = _walkStack.Pop();
                if (current == null || current.IsHidden || !current.IsVisible)
                {
                    continue;
                }

                string id = current.Id;
                if (!string.IsNullOrEmpty(id))
                {
                    if (string.Equals(id, "TopPanelParent", StringComparison.Ordinal))
                    {
                        AnchorRect rect = ToLogicalRect(current, invScale);
                        if (rect.IsValid && current.IsRecursivelyVisible())
                        {
                            snapshot.TopPanelParentRect = rect;
                        }
                    }
                    else if (string.Equals(id, "NextCharacterButton", StringComparison.Ordinal))
                    {
                        AnchorRect rect = ToLogicalRect(current, invScale);
                        if (rect.IsValid && current.IsRecursivelyVisible())
                        {
                            snapshot.NextCharacterButtonRect = rect;
                        }
                    }
                    else if (string.Equals(id, "DropdownParent", StringComparison.Ordinal))
                    {
                        AnchorRect rect = ToLogicalRect(current, invScale);
                        if (rect.IsValid && current.IsRecursivelyVisible())
                        {
                            snapshot.DropdownParentRect = rect;
                        }
                    }
                    else if (string.Equals(id, "AddFocusPointContainer", StringComparison.Ordinal))
                    {
                        AnchorRect rect = ToLogicalRect(current, invScale);
                        if (rect.IsValid && current.IsRecursivelyVisible())
                        {
                            snapshot.AddFocusContainerRect = rect;
                        }
                    }
                    else if (string.Equals(id, "PerkSelectionBarContainer", StringComparison.Ordinal))
                    {
                        AnchorRect rect = ToLogicalRect(current, invScale);
                        if (rect.IsValid && current.IsRecursivelyVisible())
                        {
                            snapshot.PerkSelectionBarRect = rect;
                        }
                    }
                }

                int childCount = current.ChildCount;
                for (int i = childCount - 1; i >= 0; i--)
                {
                    Widget child = current.GetChild(i);
                    if (child != null && !child.IsHidden && child.IsVisible)
                    {
                        _walkStack.Push(child);
                    }
                }
            }

            return snapshot;
        }

        internal static bool TryGetBoundViewModel<TViewModel>(Widget widget, out TViewModel vm)
            where TViewModel : class
        {
            vm = null;
            if (widget == null)
            {
                return false;
            }

            // Primary path: compiled AutoGenerated prefab widget field "_datasource_Root"
            FieldInfo field = DatasourceRootFieldCache.GetOrAdd(widget.GetType(), FindDatasourceRootField);
            if (field != null)
            {
                object raw = field.GetValue(widget);
                if (raw is TViewModel typed)
                {
                    vm = typed;
                    return true;
                }
            }

            // Fallback path: uncompiled GauntletView component's _viewModel field
            GauntletView view = widget.GetComponent<GauntletView>();
            if (view != null && view._viewModel is TViewModel viewVm)
            {
                vm = viewVm;
                return true;
            }

            return false;
        }

        private static float ResolveScale(GauntletLayer overlayLayer, GauntletLayer vanillaLayer)
        {
            float scale = overlayLayer?.UIContext?.Scale ?? 0f;
            if (scale <= 0.0001f)
            {
                scale = vanillaLayer?.UIContext?.Scale ?? 1f;
            }

            return scale > 0.0001f ? scale : 1f;
        }

        private static AnchorRect ToLogicalRect(Widget widget, float invScale)
        {
            var pos = widget.GlobalPosition;
            var size = widget.Size;
            return new AnchorRect(
                pos.X * invScale,
                pos.Y * invScale,
                size.X * invScale,
                size.Y * invScale);
        }

        private static FieldInfo FindDatasourceRootField(Type widgetType)
        {
            Type cursor = widgetType;
            while (cursor != null && cursor != typeof(Widget) && cursor != typeof(object))
            {
                FieldInfo field = cursor.GetField(
                    "_datasource_Root",
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
                if (field != null)
                {
                    return field;
                }

                cursor = cursor.BaseType;
            }

            return null;
        }
    }
}
