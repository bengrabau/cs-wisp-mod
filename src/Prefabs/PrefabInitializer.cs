using UnityEngine;

namespace WispMod.Prefabs
{
    /// <summary>
    /// Polls until the vanilla prefab collections exist, then registers ours.
    /// <para>
    /// This is the primary registration trigger; the <c>EssentialScenesLoaded</c> patch is the
    /// backstop. A MonoBehaviour is used rather than a queued loading action because waiting
    /// from inside the loading queue would deadlock it — <c>LoadingManager.Update</c> peeks the
    /// head item and only dequeues once its enumerator finishes, so blocking there would stall
    /// the very actions that create the prefabs we are waiting for.
    /// </para>
    /// <para>
    /// Unity runs <c>MonoBehaviour.Update</c> before coroutine resumption within a frame, which
    /// is why this reliably wins the race. That is emergent behaviour rather than a contract,
    /// hence the backstop.
    /// </para>
    /// </summary>
    internal sealed class PrefabInitializer : MonoBehaviour
    {
        private const string ObjectName = "WispModInitializer";

        private static GameObject _host;

        private bool _done;

        /// <summary>Creates the poller if it does not already exist.</summary>
        internal static void Ensure()
        {
            if (_host != null)
            {
                return;
            }

            _host = new GameObject(ObjectName);
            _host.AddComponent<PrefabInitializer>();
        }

        private void Awake()
        {
            DontDestroyOnLoad(this);
        }

        private void Update()
        {
            if (_done)
            {
                return;
            }

            if (!PrefabRegistrar.VanillaPrefabsAvailable())
            {
                return;
            }

            _done = true;
            PrefabRegistrar.EnsureRegistered("PrefabInitializer");
        }

        /// <summary>Re-arms the poller for the next level load.</summary>
        internal static void Rearm()
        {
            if (_host == null)
            {
                return;
            }

            PrefabInitializer component = _host.GetComponent<PrefabInitializer>();
            if (component != null)
            {
                component._done = false;
            }
        }
    }
}
