using ColossalFramework;
using UnityEngine;

namespace WispMod.Simulation
{
    /// <summary>
    /// Complains on Chirper when service quality drops.
    /// <para>
    /// Purely feedback, but it is the only thing that tells a player their network is
    /// struggling without opening a panel — an oversubscribed data centre is otherwise
    /// invisible until you go looking for it.
    /// </para>
    /// </summary>
    internal static class WispChirper
    {
        /// <summary>Quality below which customers start complaining.</summary>
        private const float ComplaintThreshold = 0.9f;

        /// <summary>Quality below which the complaints get pointed.</summary>
        private const float SevereThreshold = 0.6f;

        /// <summary>
        /// Minimum simulation frames between chirps. A full sweep is 256 frames, so this is
        /// roughly one complaint every few in-game hours — enough to notice, not enough to
        /// drown out the rest of Chirper.
        /// </summary>
        private const uint FramesBetweenChirps = 256 * 12;

        private static readonly string[] Mild =
        {
            "Anyone else's internet gone weird this evening?",
            "Buffering. Again. #firstworldproblems",
            "My download speed is doing that thing where it pretends to be dial-up.",
            "Is it just me or is the wifi struggling today?"
        };

        private static readonly string[] Severe =
        {
            "THE INTERNET IS DOWN. I repeat, THE INTERNET IS DOWN.",
            "No internet for three hours. I have been forced to talk to my family.",
            "Paying for broadband and getting broken-band. Sort it out!",
            "Tried to stream a film, got a slideshow. Cancelling my subscription."
        };

        private static uint _lastChirpFrame;

        internal static void Reset()
        {
            _lastChirpFrame = 0;
        }

        /// <summary>
        /// Considers posting a complaint. Called once per completed sweep from the simulation
        /// thread; queueing a message is safe from there, as vanilla does the same from its own
        /// building code.
        /// </summary>
        internal static void Update(float serviceQuality, int subscribers)
        {
            if (!WispSettings.ChirperComplaints || subscribers <= 0)
            {
                return;
            }

            if (serviceQuality >= ComplaintThreshold)
            {
                return;
            }

            uint frame = Singleton<SimulationManager>.instance.m_currentFrameIndex;

            // Also guards the first call, when _lastChirpFrame is still zero.
            if (_lastChirpFrame != 0 && frame - _lastChirpFrame < FramesBetweenChirps)
            {
                return;
            }

            _lastChirpFrame = frame;

            string[] pool = serviceQuality < SevereThreshold ? Severe : Mild;
            string message = pool[Singleton<SimulationManager>.instance.m_randomizer.Int32(
                (uint)pool.Length)];

            try
            {
                MessageManager messages = Singleton<MessageManager>.instance;
                messages.QueueMessage(new CustomCitizenMessage(
                    messages.GetRandomResidentID(), message, null));
            }
            catch (System.Exception e)
            {
                // Never let a cosmetic complaint break the simulation step.
                Log.Exception("Failed to queue a Chirper complaint.", e);
            }
        }
    }
}
