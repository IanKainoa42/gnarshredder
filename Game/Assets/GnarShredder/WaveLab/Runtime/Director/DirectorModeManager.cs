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

        /// <summary>Read from PlayerPrefs on first use, not in the constructor:
        /// the session owns one as a field initializer, and Unity forbids
        /// PlayerPrefs from a MonoBehaviour's field initializers — the
        /// exception left the field null and every edit-mode call after it
        /// a NullReferenceException.</summary>
        public bool IsDirectorPassUnlocked
        {
            get
            {
                _unlocked ??= PlayerPrefs.GetInt(EntitlementPrefKey, 0) == 1;
                return _unlocked.Value;
            }
            private set => _unlocked = value;
        }

        private bool? _unlocked;

        /// <summary>Hands every camera to every rider regardless of the pass.
        /// Set by the session while there is no purchase path: a locked
        /// camera with no way to buy it is a dead button, and the pass is a
        /// PlayerPrefs flag nothing ever sets. The gate stays here for when
        /// StoreKit lands.</summary>
        public bool FreeCameras { get; set; }

        public bool CanCut => IsDirectorPassUnlocked || FreeCameras;

        public readonly List<CameraCutMarker> Cuts = new List<CameraCutMarker>();

        /// <summary>Normalised in and out points of the export, 0..1 along the
        /// replay. Never closer than <see cref="MinimumTrimSpan"/>.</summary>
        public float TrimIn { get; private set; }

        public float TrimOut { get; private set; } = 1f;

        public const float MinimumTrimSpan = 0.05f;

        public void SetTrimIn(float normalized)
        {
            TrimIn = Mathf.Clamp(normalized, 0f, TrimOut - MinimumTrimSpan);
        }

        public void SetTrimOut(float normalized)
        {
            TrimOut = Mathf.Clamp(normalized, TrimIn + MinimumTrimSpan, 1f);
        }

        /// <summary>Forgets the cuts and the trim; the entitlement stays.</summary>
        public void Reset()
        {
            Cuts.Clear();
            TrimIn = 0f;
            TrimOut = 1f;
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
            FreeCameras = false;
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
            if (!CanCut)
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
            if (!CanCut)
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
        public bool ShouldShowWatermark => !CanCut;
    }
}
