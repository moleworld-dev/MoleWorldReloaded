using WindEngine.Graphics.Imaging;
using WindEngine;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> CheckFloatingHouseIncome(int[] before, int gold, int xp)
    {
        // The saved profile stands at the landing tile. At this camera position
        // 30002's sprite base is (572,272) and each source tile is 30px tall.
        const int x = 554, xpBottom = 197;
        var shown = Capture("island-restaurant-upgrade-flag");
        using var coin = Resources.Get<Image>(new("mole","HudGold")).Load();
        using var star = Resources.Get<Image>(new("mole","QuestXp")).Load();
        using var numbers = Resources.Get<Image>(new("mole","HudNumbers")).Load();
        int[] Pixels(Image image)
        {
            var pixels = new int[image.Width*image.Height];
            Render.GraphicsDriver.GetImageData(image,pixels);
            return pixels;
        }
        var coinPixels = Pixels(coin.Value);
        var starPixels = Pixels(star.Value);
        var digits = Pixels(numbers.Value);
        void MatchIncome(int[] shot, int minRise, int maxRise, double minOpacity, double maxOpacity)
        {
            // Win32 redraw cadence can vary. Both rows rise by one tile per
            // second and share exactly the same fade, including the digits.
            for (int rise = minRise; rise <= maxRise; rise++)
            {
                double opacity = Math.Clamp(1-rise/90d,minOpacity,maxOpacity);
                int tested=0, matched=0;
                void Pixel(int sx,int sy,int rgba,int tint)
                {
                    if ((uint)rgba >> 24 != 255) return;
                    int pos = sy*Width+sx;
                    if (before[pos] == shot[pos]) return;
                    tested++;
                    for (int shift=0; shift<24; shift+=8)
                    {
                        double ink = ((rgba>>shift)&255) * ((tint>>shift)&255)/255d;
                        double expected = ink*opacity + ((before[pos]>>shift)&255)*(1-opacity);
                        if (Math.Abs(((shot[pos]>>shift)&255)-expected)>17) return;
                    }
                    matched++;
                }
                bool Row(int[] art,Image image,int bottom,int amount,int tint)
                {
                    tested=matched=0;
                    for (int iy=0; iy<image.Height; iy++)
                    for (int ix=0; ix<image.Width; ix++)
                        Pixel(x-image.Width/2+ix,bottom-image.Height+iy,art[iy*image.Width+ix],0xffffff);
                    if (tested<120 || matched*100<tested*87) return false;
                    tested=matched=0;
                    int left=x+20;
                    foreach (char c in "+"+amount.ToString(System.Globalization.CultureInfo.InvariantCulture))
                    {
                        int glyph=c-32;
                        for (int iy=0; iy<20; iy++)
                        for (int ix=0; ix<16; ix++)
                            Pixel(left+ix,bottom-(image.Height+20)/2+iy,
                                digits[(glyph/16*20+iy)*numbers.Value.Width + glyph%16*16+ix],tint);
                        left+=16;
                    }
                    return tested>=60 && matched*100>=tested*87;
                }
                if (Row(coinPixels,coin.Value,xpBottom-24-rise,gold,0x00f0ff) &&
                    Row(starPixels,star.Value,xpBottom-rise,xp,0xffff00)) return;
            }
            throw new InvalidOperationException($"Two rising original bitmap rewards (+{gold}, +{xp}) missing at {minRise}..{maxRise}px.");
        }
        MatchIncome(shown,0,16,.80,1);
        base.OnUpdate(TimeSpan.FromSeconds(1.4));
        yield return true;
        MatchIncome(Capture("island-restaurant-reward-fade"),40,66,.25,.56);
        base.OnUpdate(TimeSpan.FromSeconds(2));
        yield return true;
        var cleared=Capture("island-restaurant-reward-cleared");
        int restored=0, count=0;
        for(int sy=xpBottom-115;sy<xpBottom;sy++)
        for(int sx=x-22;sx<x+97;sx++)
        {
            if(shown[sy*Width+sx]==before[sy*Width+sx])continue;
            count++;
            if(cleared[sy*Width+sx]==before[sy*Width+sx])restored++;
        }
        Require(count>250 && restored*100>count*92,"Three seconds after collection the original house is visible again.");
    }
}
