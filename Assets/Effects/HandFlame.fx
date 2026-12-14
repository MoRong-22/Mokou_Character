// 前手试作：连续流动的火舌 + 独立热折射 pass。输出使用预乘 Alpha。
// uTime 为秒；深浅焰色沿用角色配置。无需噪声贴图、屏幕像素化或额外 RT。
float uTime;
float uOpacity = 1.0;
float3 uDarkColor = float3(0.65, 0.06, 0.01);
float3 uLightColor = float3(1.0, 0.72, 0.20);

// Heat 技术采样当前场景，写入另一张场景 RT。
sampler uImage0 : register(s0);
float2 uViewportSize;
float2 uCenterPixels;
float2 uHalfSizePixels;
float uStrengthPixels = 1.25;
// 屏幕空间中从手掌指向火尖的单位向量。
float2 uHeatAxis = float2(0.0, -1.0);
float uReveal = 1.0;
float uReverse = 0.0;

float Hash(float2 p)
{
    float3 q = frac(float3(p.x, p.y, p.x) * float3(0.1031, 0.1030, 0.0973));
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

float Noise(float2 p)
{
    float2 cell = floor(p);
    float2 f = frac(p);
    f = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
    return lerp(lerp(Hash(cell), Hash(cell + float2(1.0, 0.0)), f.x),
                lerp(Hash(cell + float2(0.0, 1.0)), Hash(cell + 1.0), f.x), f.y);
}

float FlameNoise(float2 p)
{
    return Noise(p) * 0.57
        + Noise(p * 2.03 + float2(7.3, 2.8)) * 0.29
        + Noise(p * 4.09 + float2(1.9, 11.7)) * 0.14;
}

float4 FlamePS(float2 uv : TEXCOORD0, float4 tint : COLOR0) : COLOR0
{
    float x = (uv.x - 0.5) * 2.0;
    // 根部锚点 UV=(0.5,0.9)，四周留空，避免矩形裁切。
    float height = (0.9 - uv.y) / 0.83;
    float h = saturate(height);
    float2 flow = float2(x * 2.7, height * 3.2 - uTime * 2.6);
    // 大尺度横摆带动细火舌，上升越高越容易分叉。
    float bend = Noise(float2(x * 1.2 + 4.6, height * 2.0 - uTime * 1.4)) - 0.5;
    float curl = Noise(flow * 0.75 + float2(9.2, 1.5)) - 0.5;
    float n = FlameNoise(flow + float2(bend * 1.7, curl * 0.65));
    float curvedX = x + bend * (0.12 + h * 0.65);
    float width = 0.64 * pow(max(1.0 - h, 0.001), 0.72);
    float density = width - abs(curvedX) + (n - 0.5) * (0.16 + h * 0.85) - h * 0.10;

    float root = smoothstep(-0.055, 0.12, height - x * x * 0.16);
    float tip = 1.0 - smoothstep(0.86, 1.02, height);
    float flame = smoothstep(-0.045, 0.085, density) * root * tip;
    float heat = saturate(density / max(width, 0.10));
    heat *= 0.78 + n * 0.22;
    float3 color = lerp(uDarkColor, uLightColor, smoothstep(0.04, 0.85, heat));
    // 外围有微弱光晕，主体保留暗焰色和内部层次，不全涂成白色。
    float glow = exp(-abs(curvedX) * 5.5 - h * 3.0) * root * tip * 0.12;
    float alpha = saturate(flame * 0.94 + glow) * saturate(uOpacity) * tint.a;
    float3 rgb = (color * flame * 0.94 + uLightColor * glow) * saturate(uOpacity);
    return float4(rgb * tint.rgb * tint.a, alpha);
}

float4 HeatPS(float2 uv : TEXCOORD0) : COLOR0
{
    float2 viewport = max(uViewportSize, 1.0);
    float2 delta = uv * viewport - uCenterPixels;
    float2 local = float2(dot(delta, float2(-uHeatAxis.y, uHeatAxis.x)), -dot(delta, uHeatAxis))
        / max(uHalfSizePixels, 1.0);
    float radius = dot(local, local);
    if (radius >= 1.0 || uOpacity <= 0.0) return tex2D(uImage0, uv);

    float mask = (1.0 - smoothstep(0.05, 1.0, radius)) * saturate(uOpacity);
    // UV 向下为正，加时间使噪声向上流。仅移动采样坐标，不改变画面颜色。
    float2 flow = local * float2(2.1, 3.3) + float2(0.0, uTime * 3.0);
    float nx = Noise(flow) - 0.5;
    float ny = Noise(flow + float2(13.5, 4.2)) - 0.5;
    float2 offset = float2(nx, ny * 0.35) * uStrengthPixels * 2.0 * mask / viewport;
    float2 inset = 0.5 / viewport;
    return tex2D(uImage0, clamp(uv + offset, inset, 1.0 - inset));
}

technique Flame
{
    pass DrawFlame { PixelShader = compile ps_3_0 FlamePS(); }
}
technique Heat
{
    pass DrawHeat { PixelShader = compile ps_3_0 HeatPS(); }
}

// ClawPoint 的三条抛物线等距。只对最近一条爪痕计算噪声，间隙处先衰减至透明。
float ClawNoise(float2 p)
{
    float2 cell = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float4 q = frac(dot(cell, float2(0.1031, 0.11369)) + float4(0, 0.1031, 0.11369, 0.21679));
    q *= q + 33.33;
    q = frac(q * (q + 3.17));
    float2 x = lerp(q.xz, q.yw, f.x);
    return 2.0 * lerp(x.x, x.y, f.y) - 1.0;
}

float4 ClawPS(float2 uv : TEXCOORD0, float4 tint : COLOR0) : COLOR0
{
    float t = (uv.x - 0.055) / 0.89;
    float h = saturate(t), arc = 4.0 * h * (1.0 - h);
    float gap = 0.205 + 0.025 * h + 0.018 * arc;
    float y = uv.y - 0.5 - 0.118 * arc;
    float lane = clamp(floor(y / gap + 0.5), -1.0, 1.0);
    // 与 ClawCanvas 一致；以游戏像素控制爪芯和火花的宽度。
    const float2 size = float2(1.40, 1.05) * 80.0;
    float d = (y - lane * gap) * size.y;
    float aa = clamp(fwidth(y) * size.y * 0.45, 0.17, 1.15);
    float travel = lerp(t, 1.0 - t, uReverse);
    float lag = uReveal - travel;
    float cooling = 1.0 - saturate(uOpacity);
    float envelope = sqrt(arc) * (1.0 - 0.12 * abs(lane));

    // 沿着爪痕卷起斜向焰舌。反手的挥动、焰尾和散开方向一起反转。
    float v = d * lerp(-1.0, 1.0, uReverse);
    float s = travel * 10.0 + v * 0.16 + uTime * 2.6;
    float2 flow = float2(s, v * 0.26 - uTime * 3.5 + lane * 11.0 + uReverse * 5.8);
    float a = ClawNoise(flow);
    float b = ClawNoise(flow * 2.17 + float2(0.73 * a, 0.65 * a + uTime));
    float2 eddy = flow * float2(3.9, 2.9) + float2(1.2 * b + 0.8 * a, 1.05 * a + v * 0.09);
    float tear = ClawNoise(eddy);
    float fine = ClawNoise(eddy * 1.92 + float2(v * 0.47 + tear, 0.73 * b + uTime));
    float curl = 0.85 * a + 0.53 * b + 0.52 * tear + 0.38 * fine;
    float blade = abs(v + 0.28 * b * envelope);
    float core = 1.0 - smoothstep(-aa, aa, blade - (0.91 - 0.68 * cooling) * envelope);
    float thread = exp2(-abs(v + envelope * (2.25 + b * 0.7)) * 2.8);
    float fringe = abs(v - envelope * (1.60 + 1.60 * curl));
    float fuel = 1.0 - fringe / max(0.4, envelope * (3.85 + 1.23 * a)) + 0.63 * tear + 0.43 * fine;
    float body = smoothstep(-0.14, 0.20, fuel);
    float plume = smoothstep(-0.5, 2.7, v) * smoothstep(0.075, 0.80, curl - v * 0.027);
    float heat = saturate(0.96 * core + 0.38 * thread + body * (0.15 + 0.35 * fuel) + 0.52 * plume);

    // 亮点随爪尖滑动；收招时从根部烧断，留下零星火屑。
    float2 delta = float2(lag * 0.89 * size.x, d);
    float r2 = dot(delta, delta);
    float flash = (1.0 - smoothstep(0.0, 0.16, cooling)) * (1.0 - smoothstep(5.0, 28.0, r2))
        * (0.84 / (1.0 + r2 * 1.6) + 0.91 * exp2(-abs(d) * 4.5 - abs(delta.x) * 0.42)
           + 0.74 * exp2(-abs(delta.x) * 4.5 - abs(d) * 0.63));
    float reveal = smoothstep(-0.017, 0.028, lag);
    float life = 1.0 - smoothstep(0.09, 0.73, cooling - 0.37 * travel - 0.29 * curl);
    float glow = exp2(-d * d * 0.069) * (0.26 + 0.08 * a);
    float mask = smoothstep(0.0, 0.088, min(h, 1.0 - h)) * (1.0 - smoothstep(0.33, 0.49, abs(d) / (size.y * gap)));
    float strength = mask * reveal * life * (1.0 - cooling * cooling);
    float3 rim = lerp(uDarkColor * 0.38, uDarkColor * 1.29, smoothstep(0.0, 0.36, heat));
    float3 color = lerp(rim, uLightColor, smoothstep(0.27, 0.86, heat));
    color = lerp(color, 1.0, smoothstep(0.86, 1.0, heat));
    float alpha = saturate(heat * 2.6 + glow) * strength;
    float3 rgb = color * alpha + uDarkColor * glow * strength + lerp(uDarkColor, uLightColor, 0.66) * (1.47 * flash);
    return float4(rgb * tint.rgb, saturate(alpha + flash)) * tint.a;
}

technique Claw
{
    pass DrawClaw { PixelShader = compile ps_3_0 ClawPS(); }
}
