using System;

namespace BreakReminder.Services
{
    public class HealthTip
    {
        public string Category { get; set; }
        public string Title { get; set; }
        public string Detail { get; set; }
        public string CategoryEn { get; set; }
        public string TitleEn { get; set; }
        public string DetailEn { get; set; }

        public HealthTip(string category, string title, string detail, string categoryEn, string titleEn, string detailEn)
        {
            Category = category;
            Title = title;
            Detail = detail;
            CategoryEn = categoryEn;
            TitleEn = titleEn;
            DetailEn = detailEn;
        }

        public string GetCategory(bool isEn) { return isEn ? CategoryEn : Category; }
        public string GetTitle(bool isEn) { return isEn ? TitleEn : Title; }
        public string GetDetail(bool isEn) { return isEn ? DetailEn : Detail; }
    }

    public static class TipsProvider
    {
        private static readonly HealthTip[] Tips = new HealthTip[]
        {
            new HealthTip("起身走动", "离开工位走一走", "站起来在房间或走廊慢走 1~2 分钟，让下肢血液重新循环起来。",
                "Walk Around", "Step away and walk", "Stand up and stroll around the room or hallway for 1–2 minutes to boost circulation."),
            new HealthTip("护眼 20-20-20", "远眺窗外放松睫状肌", "看向 6 米外的远景至少 20 秒，顺便用力眨眼 10 次湿润双眼。",
                "Eye Care 20-20-20", "Look far into the distance", "Focus on an object at least 20 feet (6m) away for 20 seconds and blink slowly 10 times."),
            new HealthTip("肩颈舒缓", "缓慢绕肩放松斜方肌", "双肩向后缓慢画大圈 10 次，再轻轻低头、后仰各保持 8 秒。",
                "Neck & Shoulders", "Slow shoulder rolls", "Roll your shoulders backward in wide circles 10 times, then gently tilt head forward and back for 8s each."),
            new HealthTip("补充水分", "起身去接一杯温水", "久坐容易忘记喝水，借这个机会起身倒一杯温水慢慢喝完。",
                "Hydration", "Grab a glass of water", "It is easy to forget to hydrate while focused. Stand up, refill your cup, and drink slowly."),
            new HealthTip("脊柱伸展", "做一次全身伸懒腰", "双手十指交叉向上举过头顶，踮起脚尖深吸一口气，舒展整条脊背。",
                "Spine Stretch", "Full-body overhead stretch", "Interlace your fingers above your head, rise onto your toes, take a deep breath, and lengthen your spine."),
            new HealthTip("手腕放松", "舒展敲键盘的双手", "伸直手臂，用另一只手轻压手背和掌心各 15 秒，预防鼠标手。",
                "Wrist Relief", "Stretch wrists & fingers", "Extend one arm forward and gently pull your fingers back and down for 15 seconds each side."),
            new HealthTip("深呼吸", "4-4-6 节律呼吸减压", "用鼻深吸气 4 秒、屏息 4 秒、缓缓呼气 6 秒，重复 4 轮清空思绪。",
                "Breathing", "4-4-6 rhythmic breathing", "Inhale through your nose for 4s, hold for 4s, exhale slowly for 6s. Repeat 4 cycles to reset focus."),
            new HealthTip("扩胸运动", "打开久坐含胸的体态", "双手在背后交握向后轻拉，打开胸腔保持 15 秒，改善圆肩驼背。",
                "Posture", "Open your chest", "Clasp your hands behind your back and gently pull back for 15 seconds to counteract slouching."),
            new HealthTip("腰背减压", "站立轻缓转腰", "双脚与肩同宽，双手叉腰左右缓慢转动腰部，缓解久坐腰椎压力。",
                "Lower Back", "Gentle standing waist twist", "Stand shoulder-width apart, hands on hips, and gently rotate your torso left and right to relieve tension."),
            new HealthTip("足踝活动", "踮脚拉伸小腿肌肉", "扶住桌沿缓慢踮起脚跟再落下，重复 15 次，促进下肢静脉回流。",
                "Ankles & Calves", "Standing calf raises", "Hold your desk lightly, slowly rise onto your tiptoes and lower back down 15 times."),
            new HealthTip("眼周热敷", "掌心搓热轻敷双眼", "双手掌心搓至微热，轻轻覆盖在闭上的眼睛上 20 秒，放松眼周神经。",
                "Eye Relaxation", "Warm palming for tired eyes", "Rub your palms together until warm and cup them gently over your closed eyes for 20 seconds."),
            new HealthTip("颈椎米字操", "轻柔活动颈部肌肉", "左右缓慢侧倾耳朵贴近肩膀（不耸肩），每侧保持 10 秒感受拉伸。",
                "Neck Mobility", "Side neck stretch", "Gently tilt your ear toward your shoulder without raising it; hold 10 seconds on each side."),
            new HealthTip("短暂放空", "让大脑离开屏幕", "不要趁休息刷手机哦！看看绿植、看看天空，给注意力真正充一次电。",
                "Mental Reset", "Unplug from all screens", "Skip checking your phone! Look at greenery or the sky to give your brain a real recharge."),
            new HealthTip("整理坐姿", "回来前检查工位姿态", "等会儿坐回电脑前，记得调整坐姿：屏幕与视线平齐，双脚平放地面。",
                "Ergonomics", "Reset your sitting posture", "Before resuming work, check your alignment: top of monitor at eye level, feet flat on the floor.")
        };

        private static readonly Random Rng = new Random();
        private static int _lastIndex = -1;

        public static HealthTip[] GetAllTips()
        {
            return Tips;
        }

        public static HealthTip GetNextTip()
        {
            int idx = Rng.Next(Tips.Length);
            if (Tips.Length > 1 && idx == _lastIndex)
            {
                idx = (idx + 1) % Tips.Length;
            }
            _lastIndex = idx;
            return Tips[idx];
        }
    }
}
