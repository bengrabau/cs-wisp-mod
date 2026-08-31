namespace WispMod.Network
{
    /// <summary>
    /// The backhaul network linking data centres to towers.
    /// <para>
    /// Deliberately a bare <see cref="PlayerNetAI"/> rather than a <c>WaterPipeAI</c> subclass.
    /// <c>WaterPipeAI.UpdateNode</c> writes water, sewage and heating buffers onto the owning
    /// building and raises <c>Notification.Problem1.WaterNotConnected</c> — all wrong for us,
    /// and it also spawns junction buildings we do not want.
    /// </para>
    /// <para>
    /// Connectivity is computed by our own pulse-group flood fill in a later phase, modelled
    /// on <c>WaterManager</c> but running over nets carrying
    /// <see cref="Prefabs.WispItemClasses.Backhaul"/>.
    /// </para>
    /// </summary>
    public class BackhaulNetAI : PlayerNetAI
    {
        /// <summary>Backhaul is a buried cable, so it behaves like a pipe underground.</summary>
        public override bool BuildUnderground()
        {
            return true;
        }

        public override bool SupportUnderground()
        {
            return true;
        }

        /// <summary>
        /// Switches the camera into the water info view while the backhaul tool is active.
        /// <para>
        /// This is what makes a buried network usable. Nets on
        /// <see cref="ItemClass.Layer.WaterPipes"/> are invisible and unselectable in the
        /// default view — the tool raycast there accepts <c>Layer.Default</c> only — so
        /// without this the player is drawing blind and cannot bulldoze what they placed.
        /// </para>
        /// <para>
        /// We borrow the water view because that is the one whose raycast includes the
        /// WaterPipes layer; it is not a statement about carrying water.
        /// </para>
        /// </summary>
        public override void GetPlacementInfoMode(out InfoManager.InfoMode mode,
            out InfoManager.SubInfoMode subMode, float elevation)
        {
            mode = InfoManager.InfoMode.Water;
            subMode = InfoManager.SubInfoMode.PipeWater;
        }

        /// <summary>
        /// Backhaul joins only to backhaul.
        /// <para>
        /// Without this it happily merges into water mains: node snapping matches on service,
        /// sub-service and layer — never level — and we share all three with Water Pipe. A
        /// shared node would be nonsense physically and would let connectivity leak through
        /// the plumbing once the flood fill exists.
        /// </para>
        /// <para>
        /// The engine requires both nets to agree (<c>a.CanConnect(b) &amp;&amp; b.CanConnect(a)</c>),
        /// so refusing from our side alone is enough.
        /// </para>
        /// </summary>
        public override bool CanConnect(NetInfo other)
        {
            return other != null && other.m_netAI is BackhaulNetAI;
        }
    }
}
