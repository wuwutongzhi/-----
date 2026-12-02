using System;
using System.Collections.Generic;

namespace DesktopGame
{
    /// <summary>
    /// Allocates and normalizes desktop icon grid coordinates across folders and files,
    /// reserving column 0 rows 0..(BuiltInDesktopIconCount - 1) for built-in desktop icons.
    /// </summary>
    internal static class DesktopGridAllocator
    {
        public static (int col, int row) FindNearestFreeCell(
            IReadOnlyList<ComputerFolderRecord> userFolders,
            IReadOnlyList<ComputerFileRecord> files,
            int desiredCol,
            int desiredRow,
            int maxCols,
            int maxRows,
            string excludeId = null)
        {
            int cols = Math.Max(2, maxCols);
            int rows = Math.Max(ComputerFileSystemStore.BuiltInDesktopIconCount + 1, maxRows);
            int clampedCol = Math.Clamp(desiredCol < 0 ? 1 : desiredCol, 0, cols - 1);
            int clampedRow = Math.Clamp(desiredRow < 0 ? 0 : desiredRow, 0, rows - 1);

            var occupied = CollectOccupiedCells(userFolders, files, excludeId);
            if (!occupied.Contains((clampedCol, clampedRow)))
                return (clampedCol, clampedRow);

            int bestCol = clampedCol;
            int bestRow = clampedRow;
            int bestDistSq = int.MaxValue;
            bool found = false;

            for (int c = 0; c < cols; c++)
            {
                for (int r = 0; r < rows; r++)
                {
                    if (occupied.Contains((c, r)))
                        continue;

                    int dc = c - clampedCol;
                    int dr = r - clampedRow;
                    int distSq = dc * dc + dr * dr;
                    if (!found || distSq < bestDistSq)
                    {
                        found = true;
                        bestDistSq = distSq;
                        bestCol = c;
                        bestRow = r;
                    }
                }
            }

            return found ? (bestCol, bestRow) : (cols - 1, rows - 1);
        }

        public static void NormalizePositions(
            IReadOnlyList<ComputerFolderRecord> userFolders,
            IReadOnlyList<ComputerFileRecord> files,
            int maxCols = 12,
            int maxRows = 7)
        {
            var usedCells = new HashSet<(int, int)>();
            for (int r = 0; r < ComputerFileSystemStore.BuiltInDesktopIconCount; r++)
                usedCells.Add((0, r));

            if (userFolders != null)
            {
                for (int i = 0; i < userFolders.Count; i++)
                {
                    var f = userFolders[i];
                    if (!string.Equals(f.ParentId, ComputerFileSystemStore.DesktopId, StringComparison.Ordinal))
                    {
                        f.DesktopColumn = -1;
                        f.DesktopRow = -1;
                        continue;
                    }

                    if (f.DesktopColumn >= 0 && f.DesktopRow >= 0 && usedCells.Add((f.DesktopColumn, f.DesktopRow)))
                        continue;

                    var (col, row) = FindFirstFreeCell(usedCells, maxCols, maxRows);
                    f.DesktopColumn = col;
                    f.DesktopRow = row;
                    usedCells.Add((col, row));
                }
            }

            if (files != null)
            {
                for (int i = 0; i < files.Count; i++)
                {
                    var f = files[i];
                    if (!string.Equals(f.ParentId, ComputerFileSystemStore.DesktopId, StringComparison.Ordinal))
                    {
                        f.DesktopColumn = -1;
                        f.DesktopRow = -1;
                        continue;
                    }

                    if (f.DesktopColumn >= 0 && f.DesktopRow >= 0 && usedCells.Add((f.DesktopColumn, f.DesktopRow)))
                        continue;

                    var (col, row) = FindFirstFreeCell(usedCells, maxCols, maxRows);
                    f.DesktopColumn = col;
                    f.DesktopRow = row;
                    usedCells.Add((col, row));
                }
            }
        }

        private static HashSet<(int, int)> CollectOccupiedCells(
            IReadOnlyList<ComputerFolderRecord> userFolders,
            IReadOnlyList<ComputerFileRecord> files,
            string excludeId)
        {
            var occupied = new HashSet<(int, int)>();
            for (int r = 0; r < ComputerFileSystemStore.BuiltInDesktopIconCount; r++)
                occupied.Add((0, r));

            if (userFolders != null)
            {
                for (int i = 0; i < userFolders.Count; i++)
                {
                    var f = userFolders[i];
                    if (!string.Equals(f.ParentId, ComputerFileSystemStore.DesktopId, StringComparison.Ordinal))
                        continue;
                    if (!string.IsNullOrEmpty(excludeId) && string.Equals(f.Id, excludeId, StringComparison.Ordinal))
                        continue;
                    if (f.DesktopColumn >= 0 && f.DesktopRow >= 0)
                        occupied.Add((f.DesktopColumn, f.DesktopRow));
                }
            }

            if (files != null)
            {
                for (int i = 0; i < files.Count; i++)
                {
                    var f = files[i];
                    if (!string.Equals(f.ParentId, ComputerFileSystemStore.DesktopId, StringComparison.Ordinal))
                        continue;
                    if (!string.IsNullOrEmpty(excludeId) && string.Equals(f.Id, excludeId, StringComparison.Ordinal))
                        continue;
                    if (f.DesktopColumn >= 0 && f.DesktopRow >= 0)
                        occupied.Add((f.DesktopColumn, f.DesktopRow));
                }
            }

            return occupied;
        }

        private static (int col, int row) FindFirstFreeCell(HashSet<(int, int)> occupied, int maxCols, int maxRows)
        {
            for (int c = 1; c < maxCols; c++)
            {
                for (int r = 0; r < maxRows; r++)
                {
                    if (!occupied.Contains((c, r)))
                        return (c, r);
                }
            }
            return (1, 0);
        }
    }
}
