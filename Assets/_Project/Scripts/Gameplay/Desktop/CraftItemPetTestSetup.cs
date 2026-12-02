using System;
using System.IO;
using UnityEngine;
using VContainer;
using WWEvent;
using WWItem;

namespace DesktopGame
{
    internal static class CraftItemPetTestSetup
    {
        private static readonly string[] StarterGiftIds =
        {
            "zip_pixel_person", "zip_first_words", "zip_rhythm", "zip_number_game",
            "zip_vivian_driver", "zip_night_wallpaper", "zip_summer_outfit"
        };

        internal static void Register(IContainerBuilder builder, ItemCatalog itemCatalog)
        {
            builder.Register(_ => new GameSaveManager(Path.Combine(Application.temporaryCachePath,
                "CraftItemPetTest", Guid.NewGuid().ToString("N"))), Lifetime.Singleton);

            // Resolve the desktop's save participants against the test session's own save manager.
            builder.Register<PetStateStore>(Lifetime.Singleton);
            builder.Register<BrowserHistoryStore>(Lifetime.Singleton);
            builder.Register<BrowserResourceStore>(Lifetime.Singleton);
            builder.Register<XSiteLikeStore>(Lifetime.Singleton);
            builder.Register<XSiteFollowStore>(Lifetime.Singleton);
            builder.Register<ComputerFileSystemStore>(Lifetime.Singleton);
            var growthCatalog = Resources.Load<DesktopPetGrowthCatalog>(DesktopPetGrowthCatalog.ResourceName);
            if (growthCatalog != null)
                builder.RegisterInstance(growthCatalog);
            builder.Register(container => new DesktopPetGrowth(
                container.Resolve<PetStateStore>(),
                container.Resolve<ComputerFileSystemStore>(),
                growthCatalog,
                container.Resolve<IEventBus>()), Lifetime.Singleton);
            builder.Register<ChatSaveStore>(Lifetime.Singleton);
            builder.Register<DesktopAppStore>(Lifetime.Singleton);
            builder.Register<StoryProgressService>(Lifetime.Singleton);
            builder.RegisterBuildCallback(container =>
            {
                container.Resolve<DesktopSession>().IsCraftItemPetTest = true;
                container.Resolve<PetStateStore>();
                container.Resolve<BrowserHistoryStore>();
                container.Resolve<BrowserResourceStore>();
                container.Resolve<XSiteLikeStore>();
                container.Resolve<XSiteFollowStore>();
                container.Resolve<ChatSaveStore>();
                container.Resolve<DesktopAppStore>();
                container.Resolve<StoryProgressService>();
                PrepareDesktop(container.Resolve<ComputerFileSystemStore>(), itemCatalog);
            });
        }

        private static void PrepareDesktop(ComputerFileSystemStore fileSystem, ItemCatalog itemCatalog)
        {
            var state = fileSystem.CaptureState();
            foreach (var file in state.Files)
            {
                int desktopRow = file.Id switch
                {
                    "demo_desktop_fbx" => 1,
                    "demo_desktop_glow_txt" => 2,
                    _ => -1
                };
                if (desktopRow >= 0)
                {
                    file.ParentId = ComputerFileSystemStore.DesktopId;
                    file.DesktopColumn = 3;
                    file.DesktopRow = desktopRow;
                }
                else if (file.ParentId == ComputerFileSystemStore.DesktopId)
                {
                    file.ParentId = ComputerFileSystemStore.DownloadsId;
                }
            }

            state.Folders.Add(new ComputerFolderRecord
            {
                Id = "craft_item_pet_test_folder",
                ParentId = ComputerFileSystemStore.DesktopId,
                Name = "合成文件夹",
                DesktopColumn = 3,
                DesktopRow = 0
            });

            if (itemCatalog != null)
            {
                for (int i = 0; i < StarterGiftIds.Length; i++)
                {
                    string id = StarterGiftIds[i];
                    if (!itemCatalog.TryGetItem(id, out var item) ||
                        item.GetPayload<DesktopFileItemPayload>()?.Kind != ComputerFileKind.Archive)
                    {
                        Debug.LogWarning($"桌宠联调桌面找不到投喂素材 {id}。", itemCatalog);
                        continue;
                    }

                    state.Files.Add(new ComputerFileRecord
                    {
                        Id = "craft_item_pet_test_" + id,
                        ParentId = ComputerFileSystemStore.DesktopId,
                        BaseName = $"{i + 1:00} {item.DisplayName}",
                        Extension = ComputerFileExtensions.Zip,
                        ItemId = id,
                        Subtitle = item.Description,
                        PackSummary = item.Description,
                        DesktopColumn = 1 + i / 4,
                        DesktopRow = i % 4
                    });
                }
            }
            fileSystem.RestoreState(state);
        }
    }
}
