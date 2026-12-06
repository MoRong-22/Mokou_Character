// 焦边残符：固定纸形、轻微撕裂和焦痕；只在技能释放期间让边缘向上燃烧。
float uTime;
float uSeed;
float uActive;
float uReady;
float uHovered;
float uCooldown;
float2 uCardSize;
float uPadding;
float3 uDarkColor;
float3 uLightColor;

float Hash(float2 p)
{
    float3 q = frac(float3(p.x, p.y, p.x) * float3(0.1031, 0.1030, 0.0973));
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}
float Noise(float2 p)
{
    float2 c = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(Hash(c), Hash(c + float2(1,0)), f.x),
        lerp(Hash(c + float2(0,1)), Hash(c + 1.0), f.x), f.y);
}
float Box(float2 p, float2 b)
{
    float2 q = abs(p) - b;
    return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0);
}
float PaperDistance(float2 p, float2 b)
{
    // seed 只改变各张纸的缺口，纸形不随时间抖动，也不随冷却缩小。
    float2 chip = float2(Noise(float2(p.y * 0.21, uSeed * 3.7 + 1.0)),
        Noise(float2(p.x * 0.27, uSeed * 5.1 + 8.0)));
    return Box(p, b - 0.8 - chip * 2.6);
}
float4 CardPS(float4 tint : COLOR0, float2 uv : TEXCOORD0) : COLOR0
{
    float2 canvas = uCardSize + uPadding * 2.0;
    float2 p = (uv - 0.5) * canvas, b = uCardSize * 0.5;
    float d = PaperDistance(p, b);
    float paper = 1.0 - smoothstep(-0.6, 0.6, d);
    float grain = Noise(p * float2(0.75, 1.3) + uSeed * 9.0);
    float vignette = saturate(length(p / b) * 0.78);
    float3 paperColor = lerp(float3(0.93, 0.85, 0.70), float3(0.73, 0.58, 0.39), vignette * vignette);
    paperColor *= 0.97 + grain * 0.045;
    float scorch = smoothstep(-6.0, 0.7, d) * (0.6 + grain * 0.4);
    paperColor = lerp(paperColor, float3(0.23, 0.14, 0.09), scorch * 0.85);
    float innerLine = 1.0 - smoothstep(0.3, 0.8, abs(Box(p, b - 7.0)));
    paperColor = lerp(paperColor, float3(0.37, 0.21, 0.14), innerLine * 0.27);
    paperColor += uHovered * float3(0.045, 0.035, 0.020);
    float cool = step((1.0 - uCooldown) * uCardSize.y, p.y + b.y)
        * step(0.0001, uCooldown) * (1.0 - uActive);
    paperColor = lerp(paperColor, paperColor * float3(0.45, 0.49, 0.51), cool * 0.70);

    // 流场沿屏幕上方运动，顶部火舌稍长，两侧只保留细小的沿边火焰。
    float2 flow = p * float2(0.16, 0.14) + float2(uSeed * 4.1, uTime * 3.3);
    flow.x += (Noise(flow * 0.57) - 0.5) * 1.4;
    float n = Noise(flow) * 0.67 + Noise(flow * 2.07 + 3.7) * 0.33;
    float top = 1.0 - smoothstep(-b.y + 1.0, -b.y + 12.0, p.y);
    float flameHeight = 2.0 + (5.0 + top * 20.0) * smoothstep(0.24, 0.78, n);
    float outer = max(d, 0.0);
    float tongues = (1.0 - smoothstep(flameHeight * 0.3, flameHeight, outer))
        * smoothstep(-2.0, 0.8, d);
    float core = exp(-abs(d + 0.7) * 1.1);
    float heat = saturate(1.0 - outer / max(flameHeight, 1.0));
    float3 fire = lerp(uDarkColor, uLightColor, smoothstep(0.05, 0.9, heat));
    fire = lerp(fire, lerp(uLightColor, float3(1,1,1), 0.48), core * 0.65);
    float fireAlpha = saturate(tongues * 0.90 + core * 0.78) * max(uActive, uReady);
    float shadow = (1.0 - smoothstep(-1.0, 5.0, Box(p - float2(2,3), b - 1.0))) * 0.40;
    float alpha = paper + shadow * (1.0 - paper);
    float3 rgb = paperColor * paper + float3(0.025,0.018,0.014) * shadow * (1.0 - paper);
    rgb = fire * fireAlpha + rgb * (1.0 - fireAlpha);
    alpha = fireAlpha + alpha * (1.0 - fireAlpha);
    // 只有满足自爆条件的这张符卡整张燃烧；普通卡保持原来的纸张和沿边火焰。
    if (uReady > 0.5)
    {
        float stream = Noise(p * float2(0.12, 0.032) + float2(uSeed * 4.1, uTime * 2.8));
        float heatFull = saturate(n * 0.55 + stream * 0.65);
        float3 fullFire = lerp(uDarkColor, uLightColor, smoothstep(0.10, 0.80, heatFull));
        fullFire = lerp(fullFire, lerp(uLightColor, float3(1,1,1), 0.42),
            smoothstep(0.76, 1.0, heatFull) * 0.55);
        rgb = lerp(rgb, fullFire, paper * 0.98);
    }
    float clip = smoothstep(0.0, 2.0, min(min(uv.x, 1.0 - uv.x) * canvas.x,
        min(uv.y, 1.0 - uv.y) * canvas.y));
    return float4(rgb, alpha) * clip * tint;
}
technique SpellCard { pass AshAndFlame { PixelShader = compile ps_3_0 CardPS(); } }

// 就绪时替换火符贴图的动态火焰图标；不分配临时贴图或 RT。
float4 ReadyIconPS(float4 tint : COLOR0, float2 uv : TEXCOORD0) : COLOR0
{
    float h = 1.0 - uv.y;
    float x = uv.x * 2.0 - 1.0;
    float n = Noise(float2(x * 2.5 + uSeed, h * 3.0 - uTime * 2.9));
    float fine = Noise(float2(x * 6.0 + n, h * 2.0 - uTime * 4.6));
    float warp = x + (n - 0.5) * (0.15 + h * 0.45);
    float width = 0.76 * pow(saturate(1.0 - h), 0.65) + (fine - 0.5) * 0.26;
    float body = 1.0 - smoothstep(width - 0.12, width + 0.035, abs(warp));
    float base = smoothstep(0.0, 0.06, h);
    float tip = 1.0 - smoothstep(0.82 + (n - 0.5) * 0.15, 1.0, h);
    float core = saturate(1.0 - abs(warp) / max(width, 0.02)) * (1.0 - h * 0.75);
    float heat = saturate(core * 0.70 + fine * 0.50);
    float3 color = lerp(uDarkColor, uLightColor, smoothstep(0.10, 0.85, heat));
    color = lerp(color, lerp(uLightColor, float3(1,1,1), 0.58), smoothstep(0.70, 1.0, core));
    float alpha = body * base * tip;
    return float4(color * alpha, alpha) * tint;
}
technique ReadyIcon { pass Burning { PixelShader = compile ps_3_0 ReadyIconPS(); } }
