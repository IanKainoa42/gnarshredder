using System;
using System.Collections.Generic;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Manages the player's surfboard quiver and unlocks.
    /// Non-consumable IAP unlocks persist locally via PlayerPrefs.
    /// </summary>
    public sealed class BoardCatalog
    {
        private const string UnlockPrefix = "GS_BoardUnlocked_";
        private const string ActiveBoardPref = "GS_ActiveBoardId";

        public readonly List<BoardDefinition> Boards = new List<BoardDefinition>();

        public BoardDefinition ActiveBoard { get; private set; }

        public BoardCatalog()
        {
            InitializeDefaultQuiver();
            LoadActiveBoard();
        }

        private void InitializeDefaultQuiver()
        {
            Boards.Clear();
            Boards.Add(BoardDefinition.CreateDefault(BoardShapeKind.Thruster));
            Boards.Add(BoardDefinition.CreateDefault(BoardShapeKind.RetroFish));
            Boards.Add(BoardDefinition.CreateDefault(BoardShapeKind.Longboard));
            Boards.Add(BoardDefinition.CreateDefault(BoardShapeKind.Gun));
            Boards.Add(BoardDefinition.CreateDefault(BoardShapeKind.SoftTop));
        }

        public bool IsUnlocked(BoardDefinition board)
        {
            if (board == null) return false;
            if (board.IsDefaultUnlocked) return true;

            return PlayerPrefs.GetInt(UnlockPrefix + board.Id, 0) == 1;
        }

        public void Unlock(string boardId)
        {
            for (var i = 0; i < Boards.Count; i++)
            {
                if (Boards[i].Id == boardId)
                {
                    PlayerPrefs.SetInt(UnlockPrefix + boardId, 1);
                    PlayerPrefs.Save();
                    return;
                }
            }
        }

        public bool TrySelectBoard(string boardId)
        {
            for (var i = 0; i < Boards.Count; i++)
            {
                var board = Boards[i];
                if (board.Id == boardId && IsUnlocked(board))
                {
                    ActiveBoard = board;
                    PlayerPrefs.SetString(ActiveBoardPref, boardId);
                    PlayerPrefs.Save();
                    return true;
                }
            }
            return false;
        }

        private void LoadActiveBoard()
        {
            var savedId = PlayerPrefs.GetString(ActiveBoardPref, "board.thruster");
            for (var i = 0; i < Boards.Count; i++)
            {
                if (Boards[i].Id == savedId && IsUnlocked(Boards[i]))
                {
                    ActiveBoard = Boards[i];
                    return;
                }
            }
            ActiveBoard = Boards[0]; // Default to Thruster
        }

        public void ResetUnlocksForTesting()
        {
            for (var i = 0; i < Boards.Count; i++)
            {
                PlayerPrefs.DeleteKey(UnlockPrefix + Boards[i].Id);
            }
            PlayerPrefs.DeleteKey(ActiveBoardPref);
            PlayerPrefs.Save();
            ActiveBoard = Boards[0];
        }
    }
}
