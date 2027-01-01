namespace CineBalance.Audio;

/// <summary>双二阶滤波器，Direct Form II Transposed，系数归一到 a0=1。</summary>
public struct Biquad
{
    public double B0, B1, B2, A1, A2;
    public double Z1, Z2;

    public double Process(double x)
    {
        double y = B0 * x + Z1;
        Z1 = B1 * x - A1 * y + Z2;
        Z2 = B2 * x - A2 * y;
        return y;
    }

    public static Biquad HighPass(double fs, double f0, double q)
    {
        double w0 = 2.0 * Math.PI * f0 / fs;
        double cw = Math.Cos(w0);
        double alpha = Math.Sin(w0) / (2.0 * q);
        double a0 = 1.0 + alpha;
        return new Biquad
        {
            B0 = ((1.0 + cw) * 0.5) / a0,
            B1 = -(1.0 + cw) / a0,
            B2 = ((1.0 + cw) * 0.5) / a0,
            A1 = (-2.0 * cw) / a0,
            A2 = (1.0 - alpha) / a0
        };
    }

    public static Biquad Peaking(double fs, double f0, double q, double gainDb)
    {
        double w0 = 2.0 * Math.PI * f0 / fs;
        double cw = Math.Cos(w0);
        double alpha = Math.Sin(w0) / (2.0 * q);
        double a = Math.Pow(10.0, gainDb / 40.0);
        double a0 = 1.0 + alpha / a;
        return new Biquad
        {
            B0 = (1.0 + alpha * a) / a0,
            B1 = (-2.0 * cw) / a0,
            B2 = (1.0 - alpha * a) / a0,
            A1 = (-2.0 * cw) / a0,
            A2 = (1.0 - alpha / a) / a0
        };
    }

    public static Biquad LowPass(double fs, double f0, double q)
    {
        double w0 = 2.0 * Math.PI * f0 / fs;
        double cw = Math.Cos(w0);
        double alpha = Math.Sin(w0) / (2.0 * q);
        double a0 = 1.0 + alpha;
        return new Biquad
        {
            B0 = ((1.0 - cw) * 0.5) / a0,
            B1 = (1.0 - cw) / a0,
            B2 = ((1.0 - cw) * 0.5) / a0,
            A1 = (-2.0 * cw) / a0,
            A2 = (1.0 - alpha) / a0
        };
    }

    public static Biquad HighShelf(double fs, double f0, double q, double gainDb)
    {
        double w0 = 2.0 * Math.PI * f0 / fs;
        double cw = Math.Cos(w0);
        double sw = Math.Sin(w0);
        double alpha = sw / (2.0 * q);
        double a = Math.Pow(10.0, gainDb / 40.0);
        double sqrtA2Alpha = 2.0 * Math.Sqrt(a) * alpha;
        double a0 = (a + 1.0) - (a - 1.0) * cw + sqrtA2Alpha;
        return new Biquad
        {
            B0 = a * ((a + 1.0) + (a - 1.0) * cw + sqrtA2Alpha) / a0,
            B1 = -2.0 * a * ((a - 1.0) + (a + 1.0) * cw) / a0,
            B2 = a * ((a + 1.0) + (a - 1.0) * cw - sqrtA2Alpha) / a0,
            A1 = 2.0 * ((a - 1.0) - (a + 1.0) * cw) / a0,
            A2 = ((a + 1.0) - (a - 1.0) * cw - sqrtA2Alpha) / a0
        };
    }
}

/// <summary>单声道的对白均衡链：高通 → 低中频衰减 → 人声临场感提升 → 高频空气感。</summary>
public struct ChannelEq
{
    public Biquad Hpf;
    public Biquad LowMid;
    public Biquad Presence;
    public Biquad Shelf;

    public static ChannelEq Create(double fs, double clarity)
    {
        return new ChannelEq
        {
            Hpf = Biquad.HighPass(fs, 70.0, 0.7071),
            LowMid = Biquad.Peaking(fs, 320.0, 0.9, -3.0 * clarity),
            Presence = Biquad.Peaking(fs, 3000.0, 0.85, 6.0 * clarity),
            Shelf = Biquad.HighShelf(fs, 6500.0, 0.7071, 1.5 * clarity)
        };
    }

    public double Process(double x)
    {
        x = Hpf.Process(x);
        x = LowMid.Process(x);
        x = Presence.Process(x);
        x = Shelf.Process(x);
        return x;
    }

    public ChannelEq WithStatesOf(ChannelEq previous)
    {
        Hpf.Z1 = previous.Hpf.Z1; Hpf.Z2 = previous.Hpf.Z2;
        LowMid.Z1 = previous.LowMid.Z1; LowMid.Z2 = previous.LowMid.Z2;
        Presence.Z1 = previous.Presence.Z1; Presence.Z2 = previous.Presence.Z2;
        Shelf.Z1 = previous.Shelf.Z1; Shelf.Z2 = previous.Shelf.Z2;
        return this;
    }
}
