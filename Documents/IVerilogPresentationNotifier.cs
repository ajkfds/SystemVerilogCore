namespace SystemVerilogCore.Documents
{
    /// <summary>
    /// A source file that can announce that its presentation data changed.
    ///
    /// <para>
    /// The parser records an on-demand parsed instance in the project's item
    /// tree (<see cref="Data.VerilogItemProject"/>), which is UI-free now, so it
    /// can do that itself. Hosts then need to know the tree changed so they can
    /// rebuild their own nodes - the editor repaints its NavigatePanel, the
    /// language server pushes <c>rtl/hierarchyInvalidated</c>.
    /// </para>
    ///
    /// <para>
    /// <b>Why a separate contract.</b> Announcing a change is not something every
    /// source file can do (a file the host never loaded has nothing to show), and
    /// keeping it off <see cref="IVerilogSourceFile"/> keeps that contract about
    /// parsing. A host that cannot notify simply does not implement this and the
    /// announcement is skipped.
    /// </para>
    /// </summary>
    public interface IVerilogPresentationNotifier
    {
        /// <summary>
        /// Announces that this file's presentation data changed. Safe to call
        /// from any thread: subscribers do their own marshalling.
        /// </summary>
        void NotifyPresentationChanged();
    }
}
