using System;
using System.Collections.Generic;

namespace DesktopGame
{
    /// <summary>
    /// Built-in default file catalog and legacy save record migration rules for ComputerFileSystemStore.
    /// </summary>
    internal static class ComputerDefaultFilesCatalog
    {
        public const string DemoPetArchiveId = "demo_desktop_zip";
        public const string PetGuideFileId = "pet_readme";

        private const string LegacyPetGuideText =
            "双击桌面上的「桌宠」图标即可召唤薇薇安。\n右键桌宠可打开轮盘菜单切换动作、服装与设置。\n\n桌面网络：desk.local\n按住 Ctrl 单击网址，或右键选择「打开链接」。";

        private const string PetGuideText =
            "双击桌面上的「桌宠」图标召唤薇薇安。把 ZIP 拖到她身上，看看她会学到什么。\n" +
            "右键打开她当前形态的菜单。进化到 3D 后，按住右键拖动可以换个角度看。\n\n" +
            "打包方法：把配方里的文件放进同一个空文件夹，再右键打包。\n" +
            "像素萌芽：文档里的薇薇安纪念照。\n招呼记录：文档里的便笺。\n节拍练习：下载里的动作练习。\n" +
            "数列侦探：便笺 + 薇薇安纪念照。\n薇薇安驱动礼盒：薇薇安模型 + 发光驱动脚本。\n" +
            "夜色壁纸：薇薇安纪念照 + 发光驱动脚本。\n海岸衣装：把下载里的神秘附件改为 .img，再和发光驱动脚本一起打包。\n\n" +
            "桌面网络：desk.local\n按住 Ctrl 单击网址，或右键选择「打开链接」。";

        public static List<ComputerFileRecord> CreateDefaultFiles()
        {
            return new List<ComputerFileRecord>
            {
                new()
                {
                    Id = "startup_message",
                    ParentId = ComputerFileSystemStore.RootId,
                    BaseName = "开机留言",
                    Extension = ComputerFileExtensions.Txt,
                    IsBuiltIn = true,
                    TextContent = "桌面已经准备好了。\n\n以后，这里会住进一位新朋友。\n\n（小贴士：右键任意文件重命名并修改后缀名，例如 .txt / .story / .img，会改变文件的呈现方式哦！）"
                },
                new()
                {
                    Id = "note",
                    ParentId = ComputerFileSystemStore.DocumentsId,
                    BaseName = "便笺",
                    Extension = ComputerFileExtensions.Txt,
                    IsBuiltIn = true,
                    ItemId = "txt_note_builtin",
                    TextContent = "给桌上的小家伙留个位置。\n\n试试把这份便笺重命名成「便笺.story」看看会发生什么？"
                },
                new()
                {
                    Id = "vivian_poster",
                    ParentId = ComputerFileSystemStore.DocumentsId,
                    BaseName = "薇薇安纪念照",
                    Extension = ComputerFileExtensions.Img,
                    IsBuiltIn = true,
                    ImageKey = ComputerFileSystemStore.ImageKeyVivianCombat,
                    Subtitle = "薇薇安的桌面留念照（试试改后缀成 .txt，看看照片背面写了什么？）",
                    CrossPayloads = new List<ComputerFileCrossPayload>
                    {
                        new()
                        {
                            Extension = ComputerFileExtensions.Txt,
                            TextContent = "【照片背面的手写字】\n\n“如果有一天你在文件夹里迷路了，点顶部路径栏就能立刻回到上一级。还有——下载文件夹里那个损坏的文件，或许换个后缀就能修好呢。”\n—— 薇薇安"
                        },
                        new()
                        {
                            Extension = ComputerFileExtensions.Story,
                            ImageKey = ComputerFileSystemStore.ImageKeyVivianCombat,
                            TextContent = "午后的阳光洒在虚拟桌面的边缘，薇薇安收起阳伞，微笑着把这张纪念照夹进了「文档」里。"
                        }
                    }
                },
                new()
                {
                    Id = PetGuideFileId,
                    ParentId = ComputerFileSystemStore.DownloadsId,
                    BaseName = "桌宠说明",
                    Extension = ComputerFileExtensions.Txt,
                    IsBuiltIn = true,
                    TextContent = PetGuideText
                },
                new()
                {
                    Id = "pet_rhythm_action",
                    ParentId = ComputerFileSystemStore.DownloadsId,
                    BaseName = "动作练习",
                    Extension = ComputerFileExtensions.Act,
                    IsBuiltIn = true,
                    ItemId = "act_vivian_happy",
                    Subtitle = "记录了薇薇安数拍子的动作，可单独打包为节拍练习。"
                },
                new()
                {
                    Id = "broadband_setup",
                    ParentId = ComputerFileSystemStore.RootId,
                    BaseName = "宽带开通单",
                    Extension = ComputerFileExtensions.Txt,
                    IsBuiltIn = true,
                    TextContent = $"初始宽带密码：{DesktopNetworkService.InitialPassword}\n\n请点击任务栏右下角的「宽带」连接。"
                },
                new()
                {
                    Id = "mystery_attachment",
                    ParentId = ComputerFileSystemStore.DownloadsId,
                    BaseName = "神秘附件",
                    Extension = ComputerFileExtensions.Err,
                    IsBuiltIn = true,
                    IsCorrupted = true,
                    CrossPayloads = new List<ComputerFileCrossPayload>
                    {
                        new()
                        {
                            Extension = ComputerFileExtensions.Img,
                            ImageKey = ComputerFileSystemStore.ImageKeyVivianSwimsuit,
                            Subtitle = "已通过修改后缀恢复隐藏图像：薇薇安 · 海岸虹影（泳装档案）"
                        },
                        new()
                        {
                            Extension = ComputerFileExtensions.Txt,
                            TextContent = "【解码成功 · 文本模式】\n\n这是一份被伪装成 .err 的隐藏档案！\n如果你把它改成 .img，可以看到里面的隐藏照片；\n改成 .story，则会以故事卡片呈现。"
                        },
                        new()
                        {
                            Extension = ComputerFileExtensions.Story,
                            ImageKey = ComputerFileSystemStore.ImageKeyVivianSwimsuit,
                            TextContent = "海风轻轻拂过海岸线。你成功修复了这份看似损坏的神秘附件——原来里面藏着薇薇安在海边留下的夏日回忆。"
                        }
                    }
                },
                new()
                {
                    Id = "gallery_evening_photo",
                    ParentId = ComputerFileSystemStore.DocumentsId,
                    BaseName = "夜色街景",
                    Extension = ComputerFileExtensions.Img,
                    IsBuiltIn = true,
                    ImageKey = ComputerFileSystemStore.ImageKeyGalleryEvening,
                    Subtitle = "雨后霓虹小巷摄影（用于测试同目录多图导航与缩略图切换）"
                },
                new()
                {
                    Id = "gallery_fuji_photo",
                    ParentId = ComputerFileSystemStore.DownloadsId,
                    BaseName = "富士山远景",
                    Extension = ComputerFileExtensions.Img,
                    IsBuiltIn = true,
                    ImageKey = ComputerFileSystemStore.ImageKeyGalleryFuji,
                    Subtitle = "清晨雪山风光（位于「下载」目录，可测试跨目录切换）"
                },
                new()
                {
                    Id = "demo_video_clip",
                    ParentId = ComputerFileSystemStore.DownloadsId,
                    BaseName = "示例录像",
                    Extension = ComputerFileExtensions.Mp4,
                    IsBuiltIn = true,
                    VideoKey = ComputerFileSystemStore.VideoKeyDemoClip,
                    ImageKey = ComputerFileSystemStore.ImageKeyVivianLogo,
                    Subtitle = "桌面媒体库示例视频片段（支持播放/暂停、进度拖拽、循环与音量调节）"
                },
                new()
                {
                    Id = "demo_video_night",
                    ParentId = ComputerFileSystemStore.DownloadsId,
                    BaseName = "街头夜景片段",
                    Extension = ComputerFileExtensions.Mp4,
                    IsBuiltIn = true,
                    VideoKey = ComputerFileSystemStore.VideoKeyDemoNight,
                    ImageKey = ComputerFileSystemStore.ImageKeyGalleryEvening,
                    Subtitle = "雨夜街景测试录像（位于「下载」目录）"
                },
                new()
                {
                    Id = "demo_video_fuji",
                    ParentId = ComputerFileSystemStore.DocumentsId,
                    BaseName = "雪山延时摄影",
                    Extension = ComputerFileExtensions.Mp4,
                    IsBuiltIn = true,
                    VideoKey = ComputerFileSystemStore.VideoKeyDemoFuji,
                    ImageKey = ComputerFileSystemStore.ImageKeyGalleryFuji,
                    Subtitle = "雪山风景测试录像（位于「文档」目录，可测试「指定文件夹」筛选）"
                },
                // ==================== Desktop WWCraft Demo Files ====================
                PetSampleArchive("rhythm", "节拍练习", "学会摇摆、跳一下和挥手。", "zip_rhythm"),
                PetSampleArchive("speech", "招呼记录", "学会说第一句话。", "zip_first_words"),
                PetSampleArchive("pixel", "像素萌芽", "解锁像素人形。", "zip_pixel_person"),
                PetSampleArchive("skills", "桌面工具箱", "学会做小游戏和改造桌面。", "zip_skills"),
                new()
                {
                    Id = "demo_desktop_fbx",
                    ParentId = ComputerFileSystemStore.DownloadsId,
                    BaseName = "薇薇安模型",
                    Extension = ComputerFileExtensions.Fbx,
                    IsBuiltIn = false,
                    ItemId = "fbx_vivian_base",
                    Subtitle = "薇薇安 3D 基础模型素材 (.fbx)"
                },
                new()
                {
                    Id = "demo_desktop_plain_txt",
                    ParentId = ComputerFileSystemStore.DownloadsId,
                    BaseName = "普通代码草稿",
                    Extension = ComputerFileExtensions.Txt,
                    IsBuiltIn = false,
                    TextContent = "// 删掉本提示行，只保留下方两行代码后按 Ctrl+S 保存，即可变为发光驱动脚本。\nvivian.unlock(\"gift_pack\");\nreturn true;"
                },
                new()
                {
                    Id = "demo_desktop_glow_txt",
                    ParentId = ComputerFileSystemStore.DownloadsId,
                    BaseName = "发光驱动脚本",
                    Extension = ComputerFileExtensions.Txt,
                    IsBuiltIn = false,
                    ItemId = "txt_code_glow_driver",
                    CompiledRuleId = "txt_code_glow_driver",
                    TextContent = "vivian.unlock(\"gift_pack\");\nreturn true;"
                }
            };
        }

        public static void MigrateLegacyRecord(ComputerFileRecord record)
        {
            if (record == null)
                return;

            MigrateLegacyItemIds(record);
            if (record.Id == PetGuideFileId &&
                record.IsBuiltIn &&
                !record.IsCorrupted &&
                record.Extension == ComputerFileExtensions.Txt &&
                record.TextContent == LegacyPetGuideText)
            {
                record.TextContent = PetGuideText;
            }
        }

        private static ComputerFileRecord PetSampleArchive(string id, string name, string summary, string itemId = null) => new()
        {
            Id = "pet_sample_" + id,
            ParentId = ComputerFileSystemStore.DownloadsId,
            BaseName = name,
            Extension = ComputerFileExtensions.Zip,
            IsBuiltIn = true,
            ItemId = itemId,
            PackSummary = summary,
            Subtitle = "桌宠投喂样例"
        };

        private static void MigrateLegacyItemIds(ComputerFileRecord record)
        {
            if (!string.IsNullOrWhiteSpace(record.ItemId))
                return;

            if (!string.IsNullOrWhiteSpace(record.MaterialId))
            {
                record.ItemId = record.MaterialId.Trim();
                return;
            }

            if (!string.IsNullOrWhiteSpace(record.CompiledRuleId))
            {
                record.ItemId = record.CompiledRuleId.Trim();
                return;
            }

            if (!string.IsNullOrWhiteSpace(record.PackRecipeId))
            {
                record.ItemId = record.PackRecipeId.Trim() switch
                {
                    "pet_demo_skills" => "zip_skills",
                    "pet_demo_rhythm" => "zip_rhythm",
                    "pet_demo_speech" => "zip_first_words",
                    "pet_demo_pixel" => "zip_pixel_person",
                    "pack_fbx_glow_demo" => "zip_vivian_driver",
                    "pet_pack_number_game" => "zip_number_game",
                    "pet_pack_night_wallpaper" => "zip_night_wallpaper",
                    "pet_pack_summer_outfit" => "zip_summer_outfit",
                    _ => record.ItemId
                };
            }
        }
    }
}
