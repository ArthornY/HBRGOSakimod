using HBRGOSakiMod.Garden;

namespace HBRGOSakiMod.Presentation;

public readonly record struct ProposalFace(string Key, string ShortName, string English)
{
    // Same ordering as the Memory Garden. Artwork keys are case-sensitive in the PCK.
    private static readonly ProposalFace[] Cast =
    [
        new("TShiina","椎名","Shiina"), new("RKaname","要乐奈","Kaname"), new("TTakamatsu","高松","Takamatsu"),
        new("AChihaya","千早","Chihaya"), new("SNagasaki","长崎","Nagasaki"), new("MWakaba","若叶","Wakaba"),
        new("RKayamori","茅森","Kayamori"), new("YIzumi","和泉","Izumi"), new("MAikawa","逢川","Aikawa"),
        new("TKunimi","国见","Kunimi"), new("TTojo","东城","Tojo"), new("KAsakura","朝仓","Asakura"),
        new("STezuka","司令官","Commander"), new("Byakko","白虎","Byakko"), new("EAoi","苍井","Aoi"),
        new("IMinase","莓","Ichigo"), new("SMinase","李","Sumomo"), new("KHiiragi","柊木","Hiiragi"),
        new("SHiguchi","樋口","Higuchi"), new("BIYamawaki","山胁","Yamawaki"), new("YBungo","丰后","Bungo"),
        new("AKanzaki","神崎","Kanzaki"), new("MTenne","天音","Tenne"), new("SSakuraba","樱庭","Sakuraba"),
        new("MSatsuki","佐月","Satsuki"), new("MNikaido","二阶堂","Nikaido"), new("IIshii","石井","Ishii"),
        new("FMikoto","命吹雪","Mikoto"), new("RMurohushi","室伏","Murofushi"), new("ADate","伊达","Date"),
        new("AMizuhara","瑞原","Mizuhara"), new("IcOhshima","一千子","Ichiko"), new("NiOhshima","二以奈","Niina"),
        new("MiOhshima","三野里","Minori"), new("YoOhshima","四叶草","Yotsuha"), new("IrOhshima","五十铃","Isuzu"),
        new("MuOhshima","六宇亚","Muua"), new("YShirakawa","白河","Shirakawa"), new("MKiryu","桐生","Kiryu"),
        new("MTsukishiro","月城","Tsukishiro"), new("SKura","藏里见","Kura"), new("CSugahara","菅原","Sugahara"),
        new("HOgasawara","小笠原","Ogasawara"), new("MYanagi","柳","Yanagi"), new("KMaruyama","丸山","Maruyama"),
        new("SHanamura","华村","Hanamura"), new("CMatsuoka","松冈","Matsuoka"), new("INatsume","夏目","Natsume"),
        new("MKurosawa","黑泽","Kurosawa"), new("CReaper","卡罗尔","Carol"), new("IRedmayne","艾琳","Irene"),
        new("MdAngelis","玛利亚","Maria"), new("VBalakrishnan","芙莉缇卡","Vritika"),
        new("LShanhua","李映夏","Li Yingxia"), new("CSkopovskaya","夏洛","Charlotta"), new("NNanase","七濑","Nanase")
    ];
    public static ProposalFace For(Member member) => Cast[(int)member];
    public string Path => ProposalSeal.Picture("cutin/" + Key +
        (Key == "YShirakawa" ? "Proposal" : "DefaultAdvCutInSurprise"));
    public static string Explosion(int frame) => ProposalSeal.Picture($"explosion/x{Math.Clamp(frame, 0, 40):00}");
}

public sealed class ProposalClock(bool quick)
{
    public float Time { get; private set; }
    public float Duration => quick ? 1.92f : 5;
    public float Leave => quick ? 1.6f : 4.5f;
    public bool Returned => Time >= Leave;
    public bool Done => Time >= Duration;
    public void Skip() => Time = Math.Max(Time, Leave);
    public void Advance(double seconds)
    {
        if (double.IsFinite(seconds)) Time = Math.Min(Duration, Time + (float)Math.Max(0, seconds));
    }
    public float Ramp(float when, float length) => Math.Clamp((Time - when) / length, 0, 1);
    private float Ease(float when, float length) => 1 - MathF.Pow(1 - Ramp(when, length), 3);
    public float Fade => Ease(0, quick ? .18f : .36f) * (1 - Ramp(quick ? 1.66f : 4.58f, quick ? .24f : .4f));
    public float Approach => Ease(0, quick ? .22f : .45f);
    public float Return => MathF.Pow(Ramp(Leave, quick ? .28f : .46f), 3);
    public float Left => quick ? Ease(.14f,.16f) : Ease(.45f,.33f);
    public float Right => quick ? Ease(.3f,.12f) : Ease(1.7f,.16f);
    public float Exit => MathF.Pow(quick ? Ramp(.66f,.1f) : Ramp(2.42f,.14f), 3);
    public float Surprise => quick ? .42f : 1.86f;
    public float Boom => quick ? .72f : 2.5f;
    public float Soul => quick ? 1.22f : 3.38f;
    public float Stamp => quick ? 1.36f : 3.62f;
    public float Ding => quick ? 1.26f : 3.5f;
    public bool Burned => Time >= (quick ? .76f : 2.56f);
    private float Frame => (Time - Boom) * (quick ? 48 : 36);
    public float Fire => Frame < 0 ? 0 : Math.Clamp(((quick ? 31 : 40) - Frame) / 11, 0, 1);
    public int Index => Math.Clamp((int)MathF.Round(Frame), 0, 40);
    public float San => quick ? 0 : Ramp(3.82f, .45f) * (1 - Ramp(Leave, .2f));
    public int Letters(int first, int second) => quick ? Time >= .2f ? first + second : 0 :
        (int)MathF.Round(first * Ramp(.8f,.22f)) + (int)MathF.Round(second * Ramp(1.1f,.3f));
}
