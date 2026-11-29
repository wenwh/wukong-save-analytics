namespace Wukong;

internal record Shrine(string Name, params long[] Ids);
internal record ShrineChapter(Completion? Progress, string[]? Active, string[]? Unmatched);
internal static class ShrineCatalog
{
    // Named temples corroborated by both the game's rebirth-point configuration and the travel guide.
    // Some different IDs unlock the same named location. Scripted and unidentified spawns are omitted.
    private static readonly Shrine[][] Chapters =
    [
        [new("前山",1003), new("林外",1002), new("观音禅院",1004), new("后山",1011), new("蛇径",1005),
         new("白雾泽",1010), new("洞内",1006), new("洞外",1012), new("见谛峰",1008), new("正殿",1009)],
        [new("村口",2002), new("井底",2016,2017), new("不济谷",2004), new("寺门",2005), new("地窖",2012),
         new("藏风山凹",2011), new("枕石坪",2009), new("碎石台",2008), new("定风桥",2006), new("定风庄",2007),
         new("镇风门",2010), new("沙门关",2501,2502), new("沙门界",2503)],
        [new("披霜道",3002), new("照鉴湖",3003,3004), new("下层",3005,3027), new("上层",3006), new("轮藏",3007),
         new("经筒外",3010), new("冲寒道",3011), new("浮屠塔",9201,9202), new("安身寺",3012), new("苦海南岸",3017),
         new("龟岛",3008,3013), new("苦海北岸",3009,3014), new("戒语廊",3015), new("一念壁",3016),
         new("快活林",3019), new("瓜田",3020), new("无忧涧",3021), new("罪业塔林",3023), new("长生大道",3022),
         new("寺门",3024), new("大殿",3026), new("梅见峰",6201,6202,6203,6204)],
        [new("朱家大院",4003), new("上层",4004), new("碎玉池",4007), new("花间桥",4010), new("中层",4009),
         new("千红窟",4013), new("绝想崖",4012), new("堕龙壁",4014), new("底层",4018), new("若仙庵",4020),
         new("濯垢泉",4022), new("万慈窟",4023), new("山道",4021,4024), new("虎蛇虫林",4026),
         new("观门",4027), new("金光苑",4028), new("千花谷",8002), new("绕仙居",8003), new("落花庄",8004), new("巢云顶",8005)],
        [new("火燎一关",5012), new("春秋寨",5002), new("灰烬台",5003), new("火燎二关",5004), new("谷口",5005),
         new("罗刹宫",5006), new("翠云殿",5011), new("火燎三关",5010), new("清凉坡",5009), new("陨砖坑",5008),
         new("炼魔坑",7002), new("洞天深处",7003), new("水火道",7004)],
        [new("青嶂道",9800,9801), new("望犀坡",9803,9807), new("见鹿林",9802,9808), new("捕螂汀",9806,9809),
         new("峰回路",9804), new("天真顶",9805), new("石中境",6101)]
    ];

    public static ShrineChapter[] Match(long[]? rebirthIds)
    {
        var seen = rebirthIds?.ToHashSet();
        return Chapters.Select(chapter =>
        {
            if (seen == null) return new ShrineChapter(null, null, null);
            var active = chapter.Where(s => s.Ids.Any(seen.Contains)).Select(s => s.Name).ToArray();
            return new ShrineChapter(new(active.Length, chapter.Length), active, chapter.Select(s => s.Name).Except(active).ToArray());
        }).ToArray();
    }
}
