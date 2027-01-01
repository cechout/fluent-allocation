namespace FluentAllocation.Controls.InfoPopup
{
    // where an info popup opens and whether it is anchored on the title or the info-button:
    // - TitleAnchored: on the title, to its left
    // - Above, Below, Left, Right: on the info-button, centered on that side of it
    // (no mode flips to the other side; InfoPopupControl.ClampToWindow pulls every placement back inside the window)
    public enum PopupPlacementMode
    {
        TitleAnchored,

        Above,
        Below,
        Left,
        Right
    }
}
