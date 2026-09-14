using System;
using System.Collections.Generic;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Represents a cut on the replay timeline switching to a specific camera view.
    /// </summary>
    [Serializable]
    public struct CameraCutMarker
    {
        public float NormalizedTime; // 0.0 to 1.0 along the ride timeline
        public WaveLabCamera.ViewMode View;

        public CameraCutMarker(float normalizedTime, WaveLabCamera.ViewMode view)
        {
            NormalizedTime = Mathf.Clamp01(normalizedTime);
            View = view;
        }
    }

    /// <summary>
    /// Manages the replay camera director mode and $4.99 "Director's Pass" IAP entitlement.
    /// Free tier is strictly locked to the camera angle used during the ride.
    /// Pro tier unlocks multi-camera cutting, all vantage points, and watermark-free export.
    /// </summary>
    public sealed class DirectorModeManager
    {
        public const string ProductId = "com.ianrichardson.gnarshredder.director_pass";
        private const string EntitlementPrefKey = "GS_Entitlement_DirectorPass";

        public bool IsDirectorPassUnlocked { get; private set; }

        public readonly List<CameraCutMarker> Cuts = new List<CameraCutMarker>();

        public DirectorModeManager()
        {
            // Restore persistent entitlement state
            IsDirectorPassUnlocked = PlayerPrefs.GetInt(EntitlementPrefKey, 0) == 1;
        }

        /// <summary>
        /// Grant entitlement (called upon successful StoreKit purchase or restore).
        /// </summary>
        public void UnlockDirectorPass()
        {
            IsDirectorPassUnlocked = true;
            PlayerPrefs.SetInt(EntitlementPrefKey, 1);
            PlayerPrefs.Save();
        }

        public void ResetEntitlementForTesting()
        {
            IsDirectorPassUnlocked = false;
            PlayerPrefs.DeleteKey(EntitlementPrefKey);
            PlayerPrefs.Save();
            Cuts.Clear();
        }

        /// <summary>
        /// Evaluates which camera view should be active at the given normalized time.
        /// If free tier, strictly returns the original camera view used while surfing.
        /// If Director's Pass, resolves the timeline cut markers.
        /// </summary>
        public WaveLabCamera.ViewMode ResolveCameraForTime(float normalizedTime, WaveLabCamera.ViewMode originalRidingView)
        {
            if (!IsDirectorPassUnlocked)
            {
                // Free users are locked to what they saw during the ride
                return originalRidingView;
            }

            if (Cuts.Count == 0)
            {
                return originalRidingView;
            }

            // Find the active cut marker that started at or before normalizedTime
            var activeView = originalRidingView;
            var latestCutTime = -1f;

            for (var i = 0; i < Cuts.Count; i++)
            {
                if (Cuts[i].NormalizedTime <= normalizedTime && Cuts[i].NormalizedTime > latestCutTime)
                {
                    latestCutTime = Cuts[i].NormalizedTime;
                    activeView = Cuts[i].View;
                }
            }

            return activeView;
        }

        /// <summary>
        /// Adds a camera cut marker. Fails if user is not on Director's Pass.
        /// </summary>
        public bool TryAddCut(float normalizedTime, WaveLabCamera.ViewMode view)
        {
            if (!IsDirectorPassUnlocked)
            {
                return false; // Requires $4.99 Director's Pass
            }

            Cuts.Add(new CameraCutMarker(normalizedTime, view));
            Cuts.Sort((a, b) => a.NormalizedTime.CompareTo(b.NormalizedTime));
            return true;
        }

        public void ClearCuts()
        {
            Cuts.Clear();
        }

        /// <summary>
        /// Watermark policy: Free users include a subtle watermark on export.
        /// Director's Pass users export clean 4K without watermark.
        /// </summary>
        public bool ShouldShowWatermark => !IsDirectorPassUnlocked;
    }
}
