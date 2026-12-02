using System.Collections.Generic;
using NUnit.Framework;

namespace DesktopGame.Tests.Editor
{
    public sealed class DesktopGridAllocatorTests
    {
        [Test]
        public void FindNearestFreeCell_ReservesBuiltInColumnZero_AndSkipsOccupied()
        {
            var folders = new List<ComputerFolderRecord>
            {
                new() { Id = "f1", ParentId = ComputerFileSystemStore.DesktopId, DesktopColumn = 1, DesktopRow = 0 }
            };
            var files = new List<ComputerFileRecord>
            {
                new() { Id = "file1", ParentId = ComputerFileSystemStore.DesktopId, DesktopColumn = 1, DesktopRow = 1 }
            };

            // Requesting (0, 0) must avoid built-in icon column 0 rows 0..BuiltInDesktopIconCount-1
            var cellFromBuiltIn = DesktopGridAllocator.FindNearestFreeCell(folders, files, 0, 0, 12, 9);
            Assert.IsFalse(cellFromBuiltIn.col == 0 && cellFromBuiltIn.row < ComputerFileSystemStore.BuiltInDesktopIconCount);
            Assert.AreNotEqual((1, 0), cellFromBuiltIn);
            Assert.AreNotEqual((1, 1), cellFromBuiltIn);

            // Excluding folder f1 frees (1, 0)
            var selfCell = DesktopGridAllocator.FindNearestFreeCell(folders, files, 1, 0, 12, 9, excludeId: "f1");
            Assert.AreEqual((1, 0), selfCell);
        }

        [Test]
        public void NormalizePositions_ResolvesDuplicatesAndClearsNonDesktopItems()
        {
            var folders = new List<ComputerFolderRecord>
            {
                new() { Id = "f_desk_1", ParentId = ComputerFileSystemStore.DesktopId, DesktopColumn = 2, DesktopRow = 2 },
                new() { Id = "f_desk_dup", ParentId = ComputerFileSystemStore.DesktopId, DesktopColumn = 2, DesktopRow = 2 },
                new() { Id = "f_docs", ParentId = ComputerFileSystemStore.DocumentsId, DesktopColumn = 4, DesktopRow = 4 }
            };
            var files = new List<ComputerFileRecord>
            {
                new() { Id = "file_builtin_slot", ParentId = ComputerFileSystemStore.DesktopId, DesktopColumn = 0, DesktopRow = 0 },
                new() { Id = "file_docs", ParentId = ComputerFileSystemStore.DocumentsId, DesktopColumn = 3, DesktopRow = 3 }
            };

            DesktopGridAllocator.NormalizePositions(folders, files);

            Assert.AreEqual((2, 2), (folders[0].DesktopColumn, folders[0].DesktopRow));
            Assert.AreNotEqual((2, 2), (folders[1].DesktopColumn, folders[1].DesktopRow));
            Assert.AreEqual((-1, -1), (folders[2].DesktopColumn, folders[2].DesktopRow));
            Assert.IsFalse(files[0].DesktopColumn == 0 && files[0].DesktopRow < ComputerFileSystemStore.BuiltInDesktopIconCount);
            Assert.AreEqual((-1, -1), (files[1].DesktopColumn, files[1].DesktopRow));
        }
    }
}
