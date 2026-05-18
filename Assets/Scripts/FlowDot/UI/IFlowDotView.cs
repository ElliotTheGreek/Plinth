using UnityEngine;

namespace FlowDot.VR.UI
{
    /// <summary>
    /// Common interface for any panel surface the bottom-bar nav can show.
    /// Each implementation paints itself into the body container its
    /// <see cref="Mount"/> method receives, using the Meta-style widget
    /// primitives. <see cref="Refresh"/> is called when external state
    /// changes (auth flips, OAuth attaches, etc).
    /// </summary>
    public interface IFlowDotView
    {
        /// <summary>Stable key for the bottom-bar circle (e.g. "settings").</summary>
        string Key { get; }

        /// <summary>Title shown in the panel chrome.</summary>
        string Title { get; }

        /// <summary>Build the view inside this RectTransform. Called once.</summary>
        void Mount(RectTransform body);

        /// <summary>Re-render based on current service state.</summary>
        void Refresh();

        /// <summary>Show / hide the view's GameObject.</summary>
        void SetVisible(bool visible);

        /// <summary>True when the view's root GameObject is active.</summary>
        bool IsVisible { get; }

        /// <summary>
        /// True when the view is pinned and should NOT be hidden by a
        /// nav-circle tap on a different view. Body-resident views ignore
        /// this (they're always single-active in the wrist body).
        /// </summary>
        bool IsPinned { get; }

        /// <summary>
        /// Reposition the view in front of the user when the bottom-bar nav
        /// circle is tapped. Body-resident views (Settings) ignore this;
        /// spatial-panel views (Agent/Characters) snap their world panel to
        /// 1.5m in front of the head.
        /// </summary>
        void Recall(Camera headCamera);

        /// <summary>
        /// Called by FlowDotPanelController when the wrist body's active
        /// view changes. Lets a view slide a still-pinned spatial panel
        /// out of the way (focused=false) or back to center (focused=true)
        /// without going through the SetVisible(false)/SetVisible(true)
        /// teardown path. Default no-op via interface default — body
        /// views and unpinned spatial views can ignore.
        /// </summary>
        void OnFocusChanged(bool focused, Camera headCamera) { }
    }
}
