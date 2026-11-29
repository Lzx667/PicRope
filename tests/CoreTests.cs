using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ScreenLine.Tests
{
    internal static class CoreTests
    {
        static int passed, failed;
        static string root;

        [STAThread]
        public static void Main()
        {
            Console.OutputEncoding = Encoding.UTF8;
            root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-data", "core-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            Run("弹簧在不同帧率下有一致轨迹", delegate
            {
                var slow = new SpringMotion(0.55, 0.78, 0) { Target = 172 };
                var fast = new SpringMotion(0.55, 0.78, 0) { Target = 172 };
                for (int i = 0; i < 12; i++) slow.Step(1.0 / 30);
                for (int i = 0; i < 58; i++) fast.Step(0.4 / 58);
                Check(Math.Abs(slow.Position - fast.Position) < 0.000001 && Math.Abs(slow.Velocity - fast.Velocity) < 0.000001);
            });
            Run("动画改向时保留当前位置与速度", delegate
            {
                var motion = new SpringMotion(0.42, 0.82, -240) { Target = 0 };
                motion.Step(0.08);
                double position = motion.Position, velocity = motion.Velocity;
                motion.Target = -240;
                Check(motion.Position == position && motion.Velocity == velocity);
                motion.Step(0.001);
                Check(Math.Abs(motion.Position - position) < 3);
                motion.Step(3);
                Check(motion.Position == -240 && motion.Velocity == 0);
            });
            Run("管理目录包含其子目录", delegate { Check(FileRules.IsInside(Path.Combine(root, "captures", "a.png"), root)); });
            Run("同名前缀目录不属于管理目录", delegate { Check(!FileRules.IsInside(root + "-other\\a.png", root)); });
            Run("父目录跳转不能绕过目录边界", delegate { Check(!FileRules.IsInside(Path.Combine(root, "..", "outside.png"), root)); });
            Run("图片扩展名不区分大小写", delegate { Check(FileRules.IsImage("截图.PNG") && !FileRules.IsImage("截图.txt")); });
            Run("纯图片剪贴板可收集", delegate { Check(ClipboardRules.IsPlainImage(new[] { "Bitmap", "PNG", "DeviceIndependentBitmap" })); });
            Run("MIME PNG 剪贴板可收集", delegate { Check(ClipboardRules.IsPlainImage(new[] { "image/png" })); });
            Run("仅原生 DIB 位图的剪贴板可收集", delegate { Check(ClipboardRules.IsPlainImage(new[] { "DeviceIndependentBitmap" })); });
            Run("微信 Alt+A 的实际格式组合可收集", delegate
            {
                Check(ClipboardRules.IsPlainImage(new[] {
                    "DeviceIndependentBitmap", "application/x-capturer-status", "WeChatScreenshotFormat",
                    "image/png", "image/bmp", "image/jpeg", "image/jpg", "image/pbm", "image/pgm",
                    "image/ppm", "image/webp", "image/xbm", "image/xpm"
                }));
            });
            Run("文档与网页复制不误收集", delegate
            {
                foreach (string type in new[] { "HTML Format", "UnicodeText", "Text", "FileDrop", "Rich Text Format", "System.String" })
                    Check(!ClipboardRules.IsPlainImage(new[] { "Bitmap", type }));
            });
            Run("文字剪贴板不收集", delegate { Check(!ClipboardRules.IsPlainImage(new[] { "UnicodeText" })); });
            Run("同尺寸不同图片有不同指纹", delegate { Check(ImageContent.HashPixels(Picture(20)) != ImageContent.HashPixels(Picture(80))); });
            Run("同图片重新编码后指纹不变", delegate
            {
                var image = Picture(30);
                Check(ImageContent.HashPixels(image) == ImageContent.Decode(ImageContent.EncodeClipboard(image)).Fingerprint);
            });
            Run("图片编码保留局部透明像素", delegate
            {
                byte[] pixels = { 20, 40, 60, 0, 30, 50, 70, 128, 40, 60, 80, 255, 50, 70, 90, 255 };
                var image = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32, null, pixels, 8);
                Check(ImageContent.HashPixels(image) == ImageContent.Decode(ImageContent.EncodeClipboard(image)).Fingerprint);
            });
            Run("全零透明通道的 Windows 位图仍按不透明图片保存", delegate
            {
                byte[] pixels = { 20, 40, 60, 0, 30, 50, 70, 0 };
                var image = BitmapSource.Create(2, 1, 96, 96, PixelFormats.Bgra32, null, pixels, 8);
                byte[] encoded = ImageContent.EncodeClipboard(image);
                using (var stream = new MemoryStream(encoded))
                {
                    var decoded = new FormatConvertedBitmap(BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0], PixelFormats.Bgra32, null, 0);
                    var actual = new byte[8]; decoded.CopyPixels(actual, 8, 0);
                    Check(actual[0] == 20 && actual[3] == 255 && actual[4] == 30 && actual[7] == 255);
                }
            });
            Run("复制 PNG 原图时直接复用文件字节", delegate
            {
                byte[] file = ImageContent.EncodeClipboard(Picture(30));
                var decoder = BitmapDecoder.Create(new MemoryStream(file), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                Check(ReferenceEquals(ImageContent.ClipboardPng(decoder, file), file));
            });
            Run("复制非 PNG 图片时仍提供 PNG 数据", delegate
            {
                var encoder = new BmpBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(Picture(30)));
                byte[] file;
                using (var memory = new MemoryStream()) { encoder.Save(memory); file = memory.ToArray(); }
                var decoder = BitmapDecoder.Create(new MemoryStream(file), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                byte[] png = ImageContent.ClipboardPng(decoder, file);
                Check(BitmapDecoder.Create(new MemoryStream(png), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad) is PngBitmapDecoder);
                Check(ImageContent.Decode(png).Fingerprint == ImageContent.HashPixels(Picture(30)));
            });
            Run("复制全零透明通道的 PNG 时仍转成不透明图片", delegate
            {
                byte[] pixels = { 20, 40, 60, 0, 30, 50, 70, 0 };
                var raw = new PngBitmapEncoder(); raw.Frames.Add(BitmapFrame.Create(BitmapSource.Create(2, 1, 96, 96, PixelFormats.Bgra32, null, pixels, 8)));
                byte[] file;
                using (var memory = new MemoryStream()) { raw.Save(memory); file = memory.ToArray(); }
                var decoder = BitmapDecoder.Create(new MemoryStream(file), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                byte[] png = ImageContent.ClipboardPng(decoder, file);
                var decoded = new FormatConvertedBitmap(BitmapDecoder.Create(new MemoryStream(png), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0], PixelFormats.Bgra32, null, 0);
                var actual = new byte[8]; decoded.CopyPixels(actual, 8, 0);
                Check(actual[0] == 20 && actual[3] == 255 && actual[4] == 30 && actual[7] == 255);
            });
            Run("同一次截图的两个来源只收一次", delegate
            {
                var ledger = new CaptureReceipts();
                DateTime now = DateTime.UtcNow;
                Check(ledger.Accept("a", CaptureSource.Folder, now));
                Check(!ledger.Accept("a", CaptureSource.Clipboard, now.AddMilliseconds(100)));
            });
            Run("连续相同截图不会被尺寸或内容误过滤", delegate
            {
                var ledger = new CaptureReceipts();
                DateTime now = DateTime.UtcNow;
                Check(ledger.Accept("a", CaptureSource.Clipboard, now));
                Check(ledger.Accept("a", CaptureSource.Clipboard, now.AddMilliseconds(100)));
                Check(!ledger.Accept("a", CaptureSource.Folder, now.AddMilliseconds(200)));
                Check(!ledger.Accept("a", CaptureSource.Folder, now.AddMilliseconds(300)));
            });
            Run("不同内容跨来源都能收集", delegate
            {
                var ledger = new CaptureReceipts();
                Check(ledger.Accept("a", CaptureSource.Folder, DateTime.UtcNow));
                Check(ledger.Accept("b", CaptureSource.Clipboard, DateTime.UtcNow));
            });
            Run("去重记录过期后可重新收集", delegate
            {
                var ledger = new CaptureReceipts();
                DateTime now = DateTime.UtcNow;
                Check(ledger.Accept("a", CaptureSource.Folder, now));
                Check(ledger.Accept("a", CaptureSource.Clipboard, now.AddSeconds(6)));
            });
            Run("损坏图片会被拒绝", delegate
            {
                bool rejected = false;
                try { ImageContent.Decode(new byte[] { 1, 2, 3, 4 }); }
                catch (NotSupportedException) { rejected = true; }
                catch (IOException) { rejected = true; }
                Check(rejected);
            });
            Run("读取缩略图后文件仍可移动", delegate
            {
                string file = WritePicture("可移动.png", 50);
                var image = ImageContent.Read(file);
                File.Move(file, Path.Combine(root, "移动后.png"));
                Check(image.Thumbnail.PixelWidth > 0);
            });
            Run("取下外部图片不会删除原文件", delegate
            {
                var store = new StateStore(Path.Combine(root, "detach-profile"));
                var gallery = new Gallery(store);
                string file = WritePicture("外部图片.png", 70);
                gallery.Add(file, ImageContent.Read(file));
                gallery.Remove(gallery.Items[0]);
                Check(File.Exists(file) && gallery.Items.Count == 0);
            });
            Run("相同文件不会重复挂上", delegate
            {
                var gallery = new Gallery(new StateStore(Path.Combine(root, "duplicate-profile")));
                string file = WritePicture("同一文件.png", 90);
                var image = ImageContent.Read(file);
                gallery.Add(file, image);
                gallery.Add(file, image);
                Check(gallery.Items.Count == 1);
            });
            Run("只收集的图片不会挂上，取下后仍在图片篓", delegate
            {
                var store = new StateStore(Path.Combine(root, "basket-profile"));
                var gallery = new Gallery(store);
                string file = WritePicture("待挂.png", 100);
                var item = gallery.Collect(file, ImageContent.Read(file));
                Check(gallery.Items.Count == 0 && gallery.Collected.Single() == item);
                gallery.Add(file, item.Image);
                Check(gallery.Items.Single() == item && gallery.Collected.Count == 1);
                gallery.Remove(item);
                Check(gallery.Items.Count == 0 && gallery.Collected.Single() == item && File.Exists(file));
                var restored = new StateStore(store.Root);
                Check(restored.State.Images.Count == 0 && restored.State.Collection.Single() == file);
            });
            Run("绳子达到上限后仍保留所有收集记录", delegate
            {
                var gallery = new Gallery(new StateStore(Path.Combine(root, "basket-limit-profile")));
                for (int i = 0; i < 52; i++)
                {
                    string file = WritePicture("收集_" + i + ".png", (byte)i);
                    gallery.Add(file, ImageContent.Read(file));
                }
                Check(gallery.Items.Count == 50 && gallery.Collected.Count == 52);
                gallery.Clear();
                Check(gallery.Items.Count == 0 && gallery.Collected.Count == 52);
            });
            Run("全部取下保存失败时恢复绳上图片，不通知界面", delegate
            {
                var store = new StateStore(Path.Combine(root, "clear-failure-profile"));
                var gallery = new Gallery(store);
                string first = WritePicture("取下失败_1.png", 61), second = WritePicture("取下失败_2.png", 62);
                gallery.Add(first, ImageContent.Read(first)); gallery.Add(second, ImageContent.Read(second));
                int changes = 0; gallery.Changed += delegate { changes++; };
                string blocker = Path.Combine(store.Root, "state.json.tmp");
                Directory.CreateDirectory(blocker);
                bool saveFailed = false;
                try { gallery.Clear(); } catch (IOException) { saveFailed = true; } catch (UnauthorizedAccessException) { saveFailed = true; }
                Directory.Delete(blocker);
                Check(saveFailed && changes == 0 && gallery.Items.Select(i => i.Path).SequenceEqual(new[] { first, second })
                    && store.State.Images.SequenceEqual(new[] { first, second }) && new StateStore(store.Root).State.Images.Count == 2);
                gallery.Clear();
                Check(changes == 1 && gallery.Items.Count == 0 && new StateStore(store.Root).State.Images.Count == 0);
            });
            Run("重新挂上已编辑的图片时使用最新内容", delegate
            {
                var gallery = new Gallery(new StateStore(Path.Combine(root, "basket-edited-profile")));
                string file = WritePicture("编辑后重挂.png", 40);
                gallery.Collect(file, ImageContent.Read(file));
                File.WriteAllBytes(file, ImageContent.EncodeClipboard(Picture(150)));
                var edited = ImageContent.Read(file);
                gallery.Add(file, edited);
                Check(gallery.Items.Single().Image.Fingerprint == edited.Fingerprint);
            });
            Run("删除本地文件时同时清理挂图和收集记录", delegate
            {
                var gallery = new Gallery(new StateStore(Path.Combine(root, "basket-prune-profile")));
                string file = WritePicture("已删除.png", 120);
                gallery.Add(file, ImageContent.Read(file));
                File.Delete(file);
                gallery.Prune();
                Check(gallery.Items.Count == 0 && gallery.Collected.Count == 0);
            });
            Run("自动挂图开关保存后可恢复，旧版配置默认开启", delegate
            {
                var store = new StateStore(Path.Combine(root, "auto-hang-profile"));
                Check(store.State.AutoHang);
                store.State.AutoHang = false;
                store.Save();
                Check(!new StateStore(store.Root).State.AutoHang);
                File.WriteAllText(Path.Combine(store.Root, "state.json"), "{\"Images\":[\"旧截图.png\"]}");
                Check(new StateStore(store.Root).State.AutoHang);
            });
            Run("隔天下绳只取下之前上绳的图片，当天上绳的保留", delegate
            {
                var store = new StateStore(Path.Combine(root, "take-down-profile"));
                var gallery = new Gallery(store);
                string old = WritePicture("往天.png", 130), fresh = WritePicture("今天.png", 131);
                gallery.Add(old, ImageContent.Read(old), DateTime.UtcNow.AddDays(-2));
                gallery.Add(fresh, ImageContent.Read(fresh));
                int changes = 0; gallery.Changed += delegate { changes++; };
                DateTime today = RopeDay.Start(DateTime.Now);
                Check(gallery.TakeDownBefore(today, null) == 1);
                Check(gallery.Items.Count == 1 && FileRules.SameFile(gallery.Items[0].Path, fresh) && gallery.Collected.Count == 2 && File.Exists(old) && changes == 1);
                var restored = new StateStore(store.Root);
                Check(restored.State.Images.Count == 1 && FileRules.SameFile(restored.State.Images[0], fresh) && restored.State.Collection.Count == 2
                    && restored.State.Hung.Count == 1 && restored.State.Hung.ContainsKey(gallery.Items[0].Path));
                Check(gallery.TakeDownBefore(today, null) == 0 && changes == 1);
            });
            Run("一天从凌晨四点算起，之前的时刻仍归前一天", delegate
            {
                Check(RopeDay.Start(new DateTime(2026, 11, 24, 3, 59, 0)) == new DateTime(2026, 11, 23, 4, 0, 0));
                Check(RopeDay.Start(new DateTime(2026, 11, 24, 4, 0, 0)) == new DateTime(2026, 11, 24, 4, 0, 0));
                Check(RopeDay.Start(new DateTime(2026, 11, 24, 23, 30, 0)) == new DateTime(2026, 11, 24, 4, 0, 0));
                Check(RopeDay.Start(new DateTime(2026, 11, 25, 1, 0, 0)) == new DateTime(2026, 11, 24, 4, 0, 0));
            });
            Run("隔天下绳保留贴在桌面的图片", delegate
            {
                var gallery = new Gallery(new StateStore(Path.Combine(root, "take-down-desktop-profile")));
                string pinned = WritePicture("桌面贴图.png", 132), loose = WritePicture("绳上.png", 133);
                gallery.Add(pinned, ImageContent.Read(pinned), DateTime.UtcNow.AddDays(-1));
                gallery.Add(loose, ImageContent.Read(loose), DateTime.UtcNow.AddDays(-1));
                Check(gallery.TakeDownBefore(RopeDay.Start(DateTime.Now), item => FileRules.SameFile(item.Path, pinned)) == 1);
                Check(gallery.Items.Count == 1 && FileRules.SameFile(gallery.Items[0].Path, pinned) && gallery.Collected.Count == 2);
            });
            Run("重新挂上和桌面贴图返回后按新时间计算，编辑副本沿用原上绳时间", delegate
            {
                var gallery = new Gallery(new StateStore(Path.Combine(root, "take-down-rehang-profile")));
                string file = WritePicture("重挂.png", 134), copy = Path.Combine(root, "重挂副本.png");
                DateTime old = DateTime.UtcNow.AddDays(-2);
                gallery.Add(file, ImageContent.Read(file), old);
                File.Copy(file, copy);
                var item = gallery.Replace(gallery.Items[0], copy);
                Check(gallery.Items.Count == 1 && gallery.Items[0] == item && item.Hung == old);
                DateTime before = DateTime.UtcNow;
                gallery.Rehang(item);
                // 上绳时间写入配置时只保留到毫秒。
                DateTime saved = new StateStore(gallery.Store.Root).State.Hung[item.Path];
                Check(item.Hung >= before && Math.Abs((saved - item.Hung).TotalMilliseconds) < 1);
                Check(gallery.TakeDownBefore(RopeDay.Start(DateTime.Now), null) == 0 && gallery.Items.Count == 1);
                gallery.Remove(item);
                before = DateTime.UtcNow;
                gallery.Add(copy, ImageContent.Read(copy));
                Check(gallery.Items[0].Hung >= before && gallery.TakeDownBefore(RopeDay.Start(DateTime.Now), null) == 0);
            });
            Run("启动恢复时每张图都沿用保存的上绳时间，旧记录按文件创建时间", delegate
            {
                var gallery = new Gallery(new StateStore(Path.Combine(root, "take-down-restore-profile")));
                string first = WritePicture("恢复_1.png", 136), second = WritePicture("恢复_2.png", 137);
                DateTime older = DateTime.UtcNow.AddDays(-3), newer = DateTime.UtcNow.AddDays(-1);
                var saved = new System.Collections.Generic.Dictionary<string, DateTime> { { first, older }, { second, newer } };
                // 与启动恢复相同：每恢复一张都会保存一次，内存里的时间表随之重建。
                gallery.Restore(first, ImageContent.Read(first), saved);
                gallery.Restore(second, ImageContent.Read(second), saved);
                Check(gallery.Items[0].Hung == older && gallery.Items[1].Hung == newer);
                Check(gallery.TakeDownBefore(RopeDay.Start(DateTime.Now), null) == 2 && gallery.Items.Count == 0 && gallery.Collected.Count == 2);
                string legacy = WritePicture("旧记录.png", 138);
                gallery.Restore(legacy, ImageContent.Read(legacy), null);
                Check(gallery.Items[0].Hung == File.GetCreationTimeUtc(legacy));
                gallery.Restore(second, ImageContent.Read(second), new System.Collections.Generic.Dictionary<string, DateTime> { { second, newer } });
                Check(gallery.Items[1].Hung == newer);
            });
            Run("隔天下绳开关默认开启，旧版配置同样默认开启", delegate
            {
                var store = new StateStore(Path.Combine(root, "auto-take-down-profile"));
                Check(store.State.AutoTakeDown && store.State.Hung != null);
                store.State.AutoTakeDown = false; store.Save();
                Check(!new StateStore(store.Root).State.AutoTakeDown);
                File.WriteAllText(Path.Combine(store.Root, "state.json"), "{\"Images\":[\"旧截图.png\"]}");
                var legacy = new StateStore(store.Root);
                Check(legacy.State.AutoTakeDown && legacy.State.Hung != null && legacy.State.Hung.Count == 0 && legacy.State.Images.Single() == "旧截图.png");
            });
            Run("隔天下绳保存失败时恢复绳上图片和上绳时间，不通知界面", delegate
            {
                var store = new StateStore(Path.Combine(root, "take-down-failure-profile"));
                var gallery = new Gallery(store);
                string file = WritePicture("隔天取下失败.png", 63);
                DateTime old = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
                gallery.Add(file, ImageContent.Read(file), old);
                int changes = 0; gallery.Changed += delegate { changes++; };
                string blocker = Path.Combine(store.Root, "state.json.tmp");
                Directory.CreateDirectory(blocker);
                bool saveFailed = false;
                try { gallery.TakeDownBefore(RopeDay.Start(DateTime.Now), null); } catch (IOException) { saveFailed = true; } catch (UnauthorizedAccessException) { saveFailed = true; }
                Directory.Delete(blocker);
                Check(saveFailed && changes == 0 && gallery.Items.Count == 1 && gallery.Items[0].Hung == old
                    && store.State.Hung.Single().Value == old && new StateStore(store.Root).State.Images.Count == 1);
                Check(gallery.TakeDownBefore(RopeDay.Start(DateTime.Now), null) == 1 && changes == 1 && gallery.Items.Count == 0 && gallery.Collected.Count == 1);
            });
            Run("顶边上推展开默认开启，旧配置兼容保留原有悬停设置", delegate
            {
                var store = new StateStore(Path.Combine(root, "top-hover-profile"));
                Check(store.State.RevealOnTopPush && !store.State.RevealOnTopHover);
                store.State.RevealOnTopPush = false; store.State.RevealOnTopHover = true; store.Save();
                var restored = new StateStore(store.Root);
                Check(!restored.State.RevealOnTopPush && restored.State.RevealOnTopHover);
                store.State.RevealOnTopHover = false; store.Save();
                Check(!new StateStore(store.Root).State.RevealOnTopHover && !new StateStore(store.Root).State.RevealOnTopPush);
                File.WriteAllText(Path.Combine(store.Root, "state.json"), "{\"Images\":[\"旧截图.png\"],\"HoverPreview\":false}");
                var legacy = new StateStore(store.Root);
                Check(!legacy.State.RevealOnTopPush && legacy.State.RevealOnTopHover && !legacy.State.HoverPreview && legacy.State.Images.Single() == "旧截图.png");
            });
            Run("顶边连推两下检测：单次甩边惯性不触发，停顿或轻微回拉后再上推立即触发并冷却", delegate
            {
                var detector = new TopPushDetector();
                var t = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                // 单次快速甩向顶边（连续多包惯性过冲）绝不触发
                Check(!detector.Feed(true, true, 0, -120, t));
                Check(!detector.Feed(true, true, 0, -60, t.AddMilliseconds(10)));
                Check(!detector.Feed(true, true, 0, -80, t.AddMilliseconds(20)));
                Check(!detector.Feed(true, true, 0, -80, t.AddMilliseconds(30)));
                // 停顿 >= 45ms 后进行第二下上推，立即触发
                Check(!detector.Feed(true, true, 0, -10, t.AddMilliseconds(90)));
                Check(detector.Feed(true, true, 2, -12, t.AddMilliseconds(105)));
                // 冷却期内连推两下也不重复触发
                Check(!detector.Feed(true, true, 0, -60, t.AddMilliseconds(200)));
                Check(!detector.Feed(true, true, 0, -60, t.AddMilliseconds(280)));
                // 冷却期后：第一下上推 + 回拉离开顶边但仍在顶部区域 + 第二下上推，触发
                Check(!detector.Feed(true, true, 0, -25, t.AddMilliseconds(600)));
                Check(!detector.Feed(false, true, 0, 120, t.AddMilliseconds(640)));
                Check(detector.Feed(true, true, 0, -25, t.AddMilliseconds(700)));
                // 离开顶部区域后完全重置
                Check(!detector.Feed(false, false, 0, 300, t.AddMilliseconds(1200)));
                // 横向主导滑动不触发
                Check(!detector.Feed(true, true, 80, -25, t.AddMilliseconds(1250)));
                Check(!detector.Feed(true, true, 80, -25, t.AddMilliseconds(1330)));
                // 两下间隔超过双推时间窗（600ms）后不会拼成一次触发
                Check(!detector.Feed(true, true, 0, -40, t.AddMilliseconds(1500)));
                Check(!detector.Feed(true, true, 0, -40, t.AddMilliseconds(2200)));
            });
            Run("旧配置含 HoverWholeEdge 字段仍可兼容读取，不报错且保留悬停设置", delegate
            {
                var store = new StateStore(Path.Combine(root, "hover-zone-profile"));
                Directory.CreateDirectory(store.Root);
                File.WriteAllText(Path.Combine(store.Root, "state.json"), "{\"Images\":[\"旧截图.png\"],\"RevealOnTopHover\":true,\"HoverWholeEdge\":false}");
                var legacy = new StateStore(store.Root);
                Check(!legacy.State.RevealOnTopPush && legacy.State.RevealOnTopHover && legacy.State.Images.Single() == "旧截图.png");
            });
            Run("显隐快捷键开关默认开启，旧配置兼容，可保存恢复", delegate
            {
                var store = new StateStore(Path.Combine(root, "toggle-switch-profile"));
                Check(store.State.ToggleShortcut);
                store.State.ToggleShortcut = false; store.Save();
                Check(!new StateStore(store.Root).State.ToggleShortcut);
                File.WriteAllText(Path.Combine(store.Root, "state.json"), "{\"RevealOnTopHover\":false}");
                var legacy = new StateStore(store.Root);
                Check(legacy.State.ToggleShortcut && !legacy.State.RevealOnTopHover);
            });
            Run("静默启动默认关闭，可保存恢复且旧配置兼容", delegate
            {
                var store = new StateStore(Path.Combine(root, "silent-startup-profile"));
                Check(!store.State.SilentStartup);
                store.State.SilentStartup = true; store.Save();
                Check(new StateStore(store.Root).State.SilentStartup);
                File.WriteAllText(Path.Combine(store.Root, "state.json"), "{\"Images\":[\"旧截图.png\"]}");
                var legacy = new StateStore(store.Root);
                Check(!legacy.State.SilentStartup && legacy.State.Images.Single() == "旧截图.png");
            });
            Run("显隐快捷键兼容旧配置，自定义组合键可保存恢复", delegate
            {
                var store = new StateStore(Path.Combine(root, "toggle-shortcut-profile"));
                Check(store.State.ToggleModifiers == 3 && store.State.ToggleKey == (uint)'T');
                store.State.ToggleModifiers = 6; store.State.ToggleKey = 0x78; store.Save();
                var restored = new StateStore(store.Root);
                Check(restored.State.ToggleModifiers == 6 && restored.State.ToggleKey == 0x78);
                File.WriteAllText(Path.Combine(store.Root, "state.json"), "{\"Images\":[\"旧截图.png\"],\"CaptureModifiers\":6,\"CaptureKey\":123}");
                restored = new StateStore(store.Root);
                Check(restored.State.ToggleModifiers == 3 && restored.State.ToggleKey == (uint)'T'
                    && restored.State.CaptureModifiers == 6 && restored.State.CaptureKey == 123 && restored.State.Images.Single() == "旧截图.png");
            });
            Run("无效显隐快捷键回退默认值并保留其他配置", delegate
            {
                var store = new StateStore(Path.Combine(root, "invalid-toggle-shortcut-profile"));
                store.State.ToggleModifiers = 0; store.State.ToggleKey = 0x5B; store.State.Theme = "linen"; store.Save();
                var restored = new StateStore(store.Root);
                Check(restored.State.ToggleModifiers == 3 && restored.State.ToggleKey == (uint)'T' && restored.State.Theme == "linen");
            });
            Run("快捷键校验拒绝无修饰键、越界值和纯修饰键", delegate
            {
                Check(ShortcutRules.IsValid(3, (uint)'T') && ShortcutRules.IsValid(6, 0x7B));
                Check(!ShortcutRules.IsValid(0, 0x41) && !ShortcutRules.IsValid(16, 0x41)
                    && !ShortcutRules.IsValid(3, 0x1F) && !ShortcutRules.IsValid(3, 0xFF));
                foreach (uint key in new uint[] { 0x5B, 0x5C, 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5 }) Check(!ShortcutRules.IsValid(3, key));
            });
            Run("设置与中文路径可持久化并原子替换", delegate
            {
                string profile = Path.Combine(root, "state-profile");
                var store = new StateStore(profile);
                store.State.Images.Add(Path.Combine(root, "中文截图.png"));
                store.Save();
                store.State.CollectClipboard = true;
                store.Save();
                var restored = new StateStore(profile);
                Check(restored.State.CollectClipboard && restored.State.Images.Single().EndsWith("中文截图.png"));
                Check(!File.Exists(Path.Combine(profile, "state.json.tmp")));
            });
            Run("旧版配置保留截图与收集设置，并使用经典主题", delegate
            {
                string profile = Path.Combine(root, "legacy-theme-profile");
                Directory.CreateDirectory(profile);
                File.WriteAllText(Path.Combine(profile, "state.json"), "{\"CollectClipboard\":true,\"Images\":[\"旧截图.png\"]}");
                var restored = new StateStore(profile);
                Check(restored.State.Theme == "classic" && restored.State.CollectClipboard && restored.State.Images.Single() == "旧截图.png");
            });
            Run("五套主题保存后可恢复，截图与收集设置保持不变", delegate
            {
                string profile = Path.Combine(root, "theme-profile");
                var store = new StateStore(profile);
                store.State.Images.Add("保留截图.png"); store.State.CollectClipboard = true;
                foreach (string theme in new[] { "classic", "linen", "porcelain", "color", "graphite" })
                {
                    store.State.Theme = theme; store.Save();
                    var restored = new StateStore(profile);
                    Check(restored.State.Theme == theme && restored.State.CollectClipboard && restored.State.Images.Single() == "保留截图.png");
                }
            });
            Run("短暂读取占用结束后仍能保存设置", delegate
            {
                string profile = Path.Combine(root, "state-lock-profile");
                var store = new StateStore(profile);
                store.Save();
                var reader = new FileStream(Path.Combine(profile, "state.json"), FileMode.Open, FileAccess.Read, FileShare.Read);
                var release = System.Threading.Tasks.Task.Run(delegate { System.Threading.Thread.Sleep(60); reader.Dispose(); });
                store.State.CollectClipboard = true;
                try { store.Save(); }
                finally { release.Wait(); }
                Check(new StateStore(profile).State.CollectClipboard);
            });
            Run("文字收集忽略空白，不创建空记录", delegate
            {
                var texts = new TextCollection(new StateStore(Path.Combine(root, "empty-texts")));
                Check(texts.Add(null) == null && texts.Add(" \r\n\t") == null && texts.Items.Count == 0);
            });
            Run("收下文字完整保留中文、缩进和换行，重复收下只保留一条", delegate
            {
                var texts = new TextCollection(new StateStore(Path.Combine(root, "exact-texts")));
                string content = "  拍摄清单\r\n\t领夹麦 🔋\n第二段  ";
                var first = texts.Add(content);
                var second = texts.Add("另一段文字");
                Check(texts.Add(content) == first && texts.Items.Count == 2 && texts.Items[0] == second && first.Content == content);
                var restored = new TextCollection(new StateStore(texts.Store.Root));
                Check(restored.Items[1].Content == content && restored.Items[1].Id == first.Id && Math.Abs((restored.Items[1].CreatedUtc - first.CreatedUtc).TotalMilliseconds) < 1);
            });
            Run("删除文字持久化，保留其他文字、截图和主题设置", delegate
            {
                var store = new StateStore(Path.Combine(root, "delete-texts"));
                store.State.Images.Add("原有图片.png"); store.State.Collection.Add("待挂截图.png"); store.State.Theme = "linen";
                var texts = new TextCollection(store);
                var removed = texts.Add("删除这段");
                var retained = texts.Add("保留这段");
                texts.Remove(removed);
                var restored = new StateStore(store.Root);
                Check(restored.State.Texts.Count == 1 && restored.State.Texts[0].Id == retained.Id && restored.State.Images.Single() == "原有图片.png"
                    && restored.State.Collection.Single() == "待挂截图.png" && restored.State.Theme == "linen");
            });
            Run("旧版配置可直接收下文字，大段文字重启后仍完整", delegate
            {
                string profile = Path.Combine(root, "large-texts"); Directory.CreateDirectory(profile);
                File.WriteAllText(Path.Combine(profile, "state.json"), "{\"Images\":[\"保留截图.png\"],\"Texts\":null}");
                var texts = new TextCollection(new StateStore(profile));
                string content = new string('中', 2200000);
                texts.Add(content);
                var restored = new StateStore(profile);
                Check(restored.State.Texts.Single().Content == content && restored.State.Images.Single() == "保留截图.png");
            });
            Run("显示屏幕选择可保存，旧版配置默认跟随鼠标", delegate
            {
                string profile = Path.Combine(root, "display-preference"); Directory.CreateDirectory(profile);
                File.WriteAllText(Path.Combine(profile, "state.json"), "{\"Images\":[\"保留截图.png\"],\"Theme\":\"linen\"}");
                var store = new StateStore(profile);
                Check(store.State.DisplayDevice == null && store.State.Images.Single() == "保留截图.png" && store.State.Theme == "linen");
                store.State.DisplayDevice = @"\\.\DISPLAY2";
                store.Save();
                var restored = new StateStore(store.Root);
                Check(restored.State.DisplayDevice == @"\\.\DISPLAY2");
                restored.State.DisplayDevice = null;
                restored.Save();
                Check(new StateStore(store.Root).State.DisplayDevice == null);
            });
            Run("缩略图不保留原文件流，像素指纹保持兼容", delegate
            {
                var original = Picture(42);
                var content = ImageContent.Decode(ImageContent.EncodeClipboard(original));
                Check(!(content.Thumbnail is BitmapImage));
                Check(content.Fingerprint == ImageContent.HashPixels(original));
            });
            Run("历史截图只读取尺寸，缩略图按需载入且缓存有界", delegate
            {
                var images = new System.Collections.Generic.List<ImageContent>();
                var field = typeof(ImageContent).GetField("thumbnail", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                for (int i = 0; i < 80; i++) images.Add(ImageContent.Read(WritePicture("缓存" + i + ".png", (byte)i), false));
                Check(images.All(image => field.GetValue(image) == null));
                foreach (var image in images) Check(image.Thumbnail.IsFrozen && image.Thumbnail.PixelWidth == 8);
                Check(images.Count(image => field.GetValue(image) != null) <= 64 && field.GetValue(images[0]) == null);
                Check(images[0].Thumbnail.PixelHeight == 4);
            });
            Console.WriteLine("核心测试：{0} 通过，{1} 失败", passed, failed);
            Environment.ExitCode = failed == 0 ? 0 : 1;
        }

        internal static BitmapSource Picture(byte color)
        {
            byte[] pixels = new byte[8 * 4 * 3];
            for (int i = 0; i < pixels.Length; i += 3) { pixels[i] = color; pixels[i + 1] = 180; pixels[i + 2] = 240; }
            var image = BitmapSource.Create(8, 4, 96, 96, PixelFormats.Rgb24, null, pixels, 24);
            image.Freeze();
            return image;
        }

        static string WritePicture(string name, byte color)
        {
            string path = Path.Combine(root, name);
            File.WriteAllBytes(path, ImageContent.EncodeClipboard(Picture(color)));
            return path;
        }

        static void Check(bool condition) { if (!condition) throw new Exception("断言未通过"); }

        static void Run(string name, Action test)
        {
            try { test(); passed++; Console.WriteLine("通过：" + name); }
            catch (Exception error) { failed++; Console.WriteLine("失败：" + name + " " + error.Message); }
        }
    }
}
