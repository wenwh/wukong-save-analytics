namespace Wukong.Desktop;

internal static class RefightNames
{
    // WeGame build 23831: BossReChallengeDesc.Id -> ConfigId -> FUStBossRushConfigDesc.
    // UIwordID selects FUStUIWordDesc.Content; otherwise ExtendID selects FUStUnitBattleInfoExtendDesc.UnitName.
    private static readonly Dictionary<long, string> Names = new()
    {
        [1] = "广智", [2] = "幽魂", [3] = "灵虚子", [4] = "波里个浪",
        [5] = "广谋", [6] = "白衣秀士", [7] = "黑风大王", [8] = "黑熊精",
        [9] = "金池长老", [10] = "赤髯龙", [11] = "浪里个波", [12] = "沙国王父子",
        [13] = "沙大郎", [14] = "虎先锋", [15] = "虎伥", [16] = "石先锋",
        [17] = "石敢当", [18] = "黄袍员外", [19] = "地狼", [20] = "小骊龙",
        [21] = "百目真人", [22] = "疯虎", [23] = "黄风大圣", [24] = "“虎先锋”",
        [25] = "蝜蝂", [26] = "亢金龙", [27] = "魔将·莲眼", [28] = "魔将·妙音",
        [29] = "青背龙", [30] = "亢金星君", [31] = "辰龙", [32] = "无量蝠",
        [33] = "不净", [34] = "不白", [35] = "浪里个浪", [36] = "不能",
        [37] = "翠笠武师", [38] = "老人参精", [39] = "海上僧", [40] = "不空",
        [41] = "黄眉", [42] = "寅虎", [43] = "赤尻马猴", [44] = "魔将·劫波",
        [45] = "二姐", [46] = "虫总兵", [47] = "琴螂仙", [48] = "黑手道人",
        [49] = "百足虫", [50] = "右手虫", [51] = "小黄龙", [52] = "波里个波",
        [53] = "猪八戒", [54] = "紫蛛儿", [55] = "百眼魔君", [56] = "蘑女",
        [57] = "靡道人", [58] = "毒敌大王", [59] = "晦月魔君", [60] = "皓斧力士",
        [61] = "石父", [62] = "急如火 · 快如风", [63] = "波浪浪", [64] = "燧统领",
        [65] = "火焰山土地", [66] = "九叶灵芝精", [67] = "燧先锋", [68] = "火灵元母",
        [69] = "赤金战车", [70] = "红孩儿", [71] = "夜叉王", [72] = "云里雾 · 雾里云",
        [73] = "兴烘掀 · 掀烘兴", [74] = "璧水金睛兽", [75] = "王灵官", [76] = "毒统领",
        [77] = "石子", [78] = "跳浪蛟", [79] = "浪波波", [80] = "步云鹿",
        [81] = "金甲犀", [82] = "碧臂螂", [83] = "大石敢当", [84] = "石猿",
        [85] = "大圣残躯", [86] = "水木兽", [87] = "二郎显圣真君",
    };

    // Sort known opponents by story chapter, then by the challenge configuration order.
    // Erlang is fought at the hidden Mount Mei in Chapter 3, despite being the last ID.
    public static int Chapter(long bossId) => bossId switch
    {
        >= 1 and <= 10 => 1,
        >= 11 and <= 25 => 2,
        >= 26 and <= 44 or 87 => 3,
        >= 45 and <= 59 => 4,
        >= 60 and <= 74 => 5,
        >= 75 and <= 86 => 6,
        _ => int.MaxValue
    };

    public static string? Find(long bossId) => Names.GetValueOrDefault(bossId);
}
