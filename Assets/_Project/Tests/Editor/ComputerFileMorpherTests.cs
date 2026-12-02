using NUnit.Framework;

namespace DesktopGame.Tests.Editor
{
    public sealed class ComputerFileMorpherTests
    {
        [Test]
        public void GetEffectiveKind_RequiresMediaKeysForImageAndVideo()
        {
            var emptyImg = new ComputerFileRecord { Extension = ComputerFileExtensions.Img };
            Assert.AreEqual(ComputerFileKind.Corrupted, ComputerFileMorpher.GetEffectiveKind(emptyImg));

            var validImg = new ComputerFileRecord { Extension = ComputerFileExtensions.Png, ImageKey = "sample_img" };
            Assert.AreEqual(ComputerFileKind.Image, ComputerFileMorpher.GetEffectiveKind(validImg));

            var emptyVideo = new ComputerFileRecord { Extension = ComputerFileExtensions.Mp4 };
            Assert.AreEqual(ComputerFileKind.Corrupted, ComputerFileMorpher.GetEffectiveKind(emptyVideo));

            var validVideo = new ComputerFileRecord { Extension = ComputerFileExtensions.Mp4, VideoKey = "sample_vid" };
            Assert.AreEqual(ComputerFileKind.Video, ComputerFileMorpher.GetEffectiveKind(validVideo));
        }

        [Test]
        public void ApplyExtensionConversion_PreservesTextAcrossStoryAndCorruptedRoundTrips()
        {
            var record = new ComputerFileRecord
            {
                Extension = ComputerFileExtensions.Txt,
                TextContent = "secret diary entry"
            };

            ComputerFileMorpher.ApplyExtensionConversion(record, ComputerFileExtensions.Story);
            record.Extension = ComputerFileExtensions.Story;
            Assert.IsFalse(record.IsCorrupted);
            Assert.AreEqual("secret diary entry", record.TextContent);
            Assert.AreEqual(ComputerFileSystemStore.ImageKeyVivianLogo, record.ImageKey);

            ComputerFileMorpher.ApplyExtensionConversion(record, ".unknown");
            record.Extension = ".unknown";
            Assert.IsTrue(record.IsCorrupted);
            Assert.IsEmpty(record.TextContent);

            ComputerFileMorpher.ApplyExtensionConversion(record, ComputerFileExtensions.Txt);
            record.Extension = ComputerFileExtensions.Txt;
            Assert.IsFalse(record.IsCorrupted);
            Assert.AreEqual("secret diary entry", record.TextContent);
        }
    }
}
