using System;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    public enum BoardShapeKind
    {
        Thruster,       // 6'0 High-Performance Shortboard (Default / Free)
        RetroFish,      // 5'8 Twin-Fin Fish (Loose, fast down the line)
        Longboard,      // 9'2 Traditional Single-Fin Log (High glide, smooth trim)
        Gun,            // 7'6 Step-Up / Big Wave Gun (Maximum fin hold, steep drops)
        SoftTop         // 7'0 Foamie (High buoyancy, bouncy damping)
    }

    /// <summary>
    /// Definition of an individual surfboard shape in the player's quiver.
    /// Maps physical hydrodynamic parameters to real-world board characteristics.
    /// </summary>
    [Serializable]
    public sealed class BoardDefinition
    {
        public string Id;
        public string DisplayName;
        public string Description;
        public BoardShapeKind Shape;
        public string StoreProductId;
        public bool IsDefaultUnlocked;
        public SurfboardTuning Tuning;

        public static BoardDefinition CreateDefault(BoardShapeKind shape)
        {
            var tuning = SurfboardTuning.Default;

            switch (shape)
            {
                case BoardShapeKind.Thruster:
                    return new BoardDefinition
                    {
                        Id = "board.thruster",
                        DisplayName = "6'0 Performance Thruster",
                        Description = "The standard high-performance all-rounder. Sharp rail bite and vertical pivot authority.",
                        Shape = BoardShapeKind.Thruster,
                        StoreProductId = "",
                        IsDefaultUnlocked = true,
                        Tuning = tuning
                    };

                case BoardShapeKind.RetroFish:
                    // Twin-fin: high buoyancy, lower lateral grip (skatey/loose), extra drive down the line
                    tuning.BuoyancyStrength *= 1.15f;
                    tuning.LateralGrip *= 0.75f;
                    tuning.CarveGrip *= 0.8f;
                    tuning.ForwardDrag *= 0.85f;
                    tuning.TailPivotBoost *= 1.3f;
                    tuning.RailCarveForce *= 1.25f;
                    return new BoardDefinition
                    {
                        Id = "board.fish.retro",
                        DisplayName = "5'8 Retro Twin Fish",
                        Description = "Fast, skatey, and loose. Wide swallowtail carries speed across flat sections with effortless drift.",
                        Shape = BoardShapeKind.RetroFish,
                        StoreProductId = "com.ianrichardson.gnarshredder.board.fish",
                        IsDefaultUnlocked = false,
                        Tuning = tuning
                    };

                case BoardShapeKind.Longboard:
                    // Longboard: massive volume, high paddle speed, wide turning radius
                    tuning.BuoyancyStrength *= 1.45f;
                    tuning.PaddleThrust *= 1.35f;
                    tuning.ForwardDrag *= 0.9f;
                    tuning.SteerTorque *= 0.65f;
                    tuning.RightingTorque *= 1.5f;
                    tuning.StanceOffset = -0.15f;
                    return new BoardDefinition
                    {
                        Id = "board.longboard.classic",
                        DisplayName = "9'2 Classic Log",
                        Description = "Early entry, effortless paddle, and graceful high-line trim. Cross-step and glide.",
                        Shape = BoardShapeKind.Longboard,
                        StoreProductId = "com.ianrichardson.gnarshredder.board.longboard",
                        IsDefaultUnlocked = false,
                        Tuning = tuning
                    };

                case BoardShapeKind.Gun:
                    // Gun: narrow pin-tail, extreme rail bite and damping for steep drops
                    tuning.LateralGrip *= 1.4f;
                    tuning.CarveGrip *= 1.5f;
                    tuning.VerticalDamping *= 1.3f;
                    tuning.RightingTorque *= 1.25f;
                    tuning.SteerTorque *= 0.85f;
                    tuning.FinStallSpeed = 0.6f;
                    return new BoardDefinition
                    {
                        Id = "board.gun.stepup",
                        DisplayName = "7'6 Big Wave Gun",
                        Description = "Built for steep drops and heavy ledges. Razor rail hold and locked-in control in critical water.",
                        Shape = BoardShapeKind.Gun,
                        StoreProductId = "com.ianrichardson.gnarshredder.board.gun",
                        IsDefaultUnlocked = false,
                        Tuning = tuning
                    };

                case BoardShapeKind.SoftTop:
                    tuning.BuoyancyStrength *= 1.3f;
                    tuning.VerticalDamping *= 0.8f;
                    tuning.LateralGrip *= 0.85f;
                    return new BoardDefinition
                    {
                        Id = "board.softtop",
                        DisplayName = "7'0 Cruiser Foamie",
                        Description = "Forgiving, buoyant, and fun. Soft rails make catching any bump effortless.",
                        Shape = BoardShapeKind.SoftTop,
                        StoreProductId = "com.ianrichardson.gnarshredder.board.softtop",
                        IsDefaultUnlocked = false,
                        Tuning = tuning
                    };

                default:
                    return new BoardDefinition { Id = "board.default", Tuning = tuning, IsDefaultUnlocked = true };
            }
        }
    }
}
