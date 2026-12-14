// 富士火山：火柱、计时火环、强化爆开和飞弹共用深浅焰色，无额外 RT。
float uTime;
float uDuration = 2.0;
float uEmpowered;
float3 uDarkColor = float3(0.65, 0.06, 0.01);
float3 uLightColor = float3(1.0, 0.72, 0.20);
float4x4 uTransform;

// 与火爪相同的四角插值噪声。每层沿着气流错开，全部在像素着色器生成。
float Noise(float2 p)
{
    float2 cell = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float4 q = frac(dot(cell, float2(0.1031, 0.11369)) + float4(0, 0.1031, 0.11369, 0.21679));
    q *= q + 33.33;
    q = frac(q * (q + 3.17));
    float2 x = lerp(q.xz, q.yw, f.x);
    return 2.0 * lerp(x.x, x.y, f.y) - 1.0;
}

// 白热只留给焰芯，边缘保留本次释放锁定的灌注色。输出预乘 Alpha。
float4 Fire(float heat, float glow)
{
    float3 rim = uDarkColor * lerp(0.38, 1.29, smoothstep(0.0, 0.36, heat));
    float3 color = lerp(rim, uLightColor, smoothstep(0.27, 0.86, heat));
    color = lerp(color, 1.0, smoothstep(0.86, 1.0, heat));
    float alpha = saturate(heat * 2.65 + glow);
    return float4(color * alpha + uDarkColor * glow, alpha);
}

float4 PillarPS(float4 tint : COLOR0, float2 uv : TEXCOORD0) : COLOR0
{
    float x = uv.x * 2.0 - 1.0, h = 1.0 - uv.y;
    float t = max(0.0, uTime);
    // 上冲时对齐 12 帧成形窗口。高处的焰舌分叉，根部仍落在命中范围内。
    float2 flow = float2(x * 2.85 + 8.0, h * 5.3 - t * 4.75);
    float a = Noise(flow);
    float b = Noise(flow * float2(2.34, 1.75) + float2(0.9 * a, 0.6 * a - t));
    float2 eddy = flow * float2(4.2, 3.2) + float2(0.82 * b + a, 1.4 * a - t * 1.4);
    float tear = Noise(eddy);
    float fine = Noise(eddy * 2.05 + float2(tear, b - t));
    float curl = 0.83 * a + 0.53 * b + 0.38 * tear + 0.23 * fine;
    float axis = x + (0.06 + 0.135 * h) * a + 0.04 * b;
    float d = abs(axis);
    float width = 0.65 - 0.17 * h - 0.36 * smoothstep(0.63, 1.0, h);
    float fuel = 1.0 - d / width + curl * (0.43 + h * 0.28) + 0.15 * tear;
    float height = h + 0.11 * d - 0.105 * curl - 0.05 * b;
    float ceiling = 1.0 - smoothstep(0.78, 0.96, height);
    float burn = smoothstep(-0.13, 0.18, fuel) * ceiling;
    float core = smoothstep(0.63, 1.25, fuel + 0.27 * b - h * 0.29);
    float wick = exp2(-abs(d - 0.37 - 0.115 * a - 0.06 * tear) * 34.0);
    float plume = smoothstep(0.35, 0.97, curl + 0.34 * fine) * (1.0 - smoothstep(0.61, 0.98, h));
    float heat = (0.19 + 0.34 * fuel + 0.32 * core) * burn + 0.52 * wick * ceiling + 0.44 * plume;
    float glow = exp2(-x * x * 3.8) * (0.21 + 0.12 * a) * (1.0 - smoothstep(0.65, 0.98, h));
    float rise = saturate((t + 1.0 / 60.0) / 0.2) * 1.09;
    float mask = (1.0 - smoothstep(rise - 0.107, rise, h - curl * 0.043))
        * smoothstep(0.0, 0.023, h) * (1.0 - smoothstep(0.88, 0.998, h))
        * (1.0 - smoothstep(0.75, 0.995, abs(x)));

    // 普通火柱由下向上断火；强化火柱在顶部聚光，与爆开的原点对齐。
    float end = saturate(1.0 + (t - uDuration) / 0.32);
    float off = smoothstep(1.2 * end - 0.17, 1.2 * end + 0.03, h + 0.065 * curl)
        * (1.0 - smoothstep(0.75, 1.0, end));
    float2 p = float2(x, (h - 0.82 * 0.88) * 7.40);
    float charge = uEmpowered * smoothstep(0.0, 1.0, end) * exp2(-dot(p,p) * 5.5);
    float ignition = exp2(-h * 18.0 - x * x * 2.9) * (1.0 - smoothstep(0.0, 0.34, t));
    mask *= lerp(off, 1.0, uEmpowered) * (1.0 - step(uDuration, t));
    return Fire(heat + charge + ignition, glow + 0.6 * charge + ignition) * tint * mask;
}

struct RingVertex { float4 Position : POSITION0; float4 Color : COLOR0; float2 UV : TEXCOORD0; };
RingVertex RingVS(RingVertex input)
{
    RingVertex output;
    output.Position = mul(float4(input.Position.xyz, 1.0), uTransform);
    output.Color = input.Color;
    output.UV = input.UV;
    return output;
}
float4 RingPS(RingVertex input) : COLOR0
{
    // 周期坐标在前后两个半环的接缝处完全相同。
    float a = input.UV.x * 6.2831853 - uTime * 7.8;
    float2 circle = float2(cos(a), sin(a));
    float v = input.UV.y * 2.0 - 1.0;
    float stream = Noise(circle * 4.8 + float2(6.7, 3.1));
    float tear = Noise(circle * 14.0 + v * 2.3 + stream);
    float d = abs(v + 0.11 * stream);
    float core = 1.0 - smoothstep(0.07, 0.30, d);
    float fire = smoothstep(-0.26, 0.29, 0.53 + 0.23 * stream + 0.25 * tear - d);
    float heat = 0.76 * core + fire * (0.36 + 0.19 * stream + 0.18 * tear);
    float4 color = Fire(heat, 0.22 * exp2(-d * d * 3.3));
    return color * float4(input.Color.rgb, 1.0) * (input.Color.a * (1.0 - smoothstep(0.65, 1.0, abs(v))));
}
float4 BurstPS(float4 tint : COLOR0, float2 uv : TEXCOORD0) : COLOR0
{
    float t = saturate(uTime / uDuration);
    float2 p = uv * 2.0 - 1.0;
    float r = length(p);
    float2 axis = p / max(r, 0.025);
    float a = Noise(axis * 4.7 + float2(7.3, t * 1.8));
    float b = Noise(axis * 11.3 + float2(1.3 * a, r * 3.6 - t * 5.0));
    float tear = Noise(axis * 24.0 + p * 6.0 + float2(b, a - t * 3.1));
    float curl = 0.73 * a + 0.48 * b + 0.39 * tear;
    float expansion = 1.0 - pow(1.0 - t, 3.0);
    float radius = 0.105 + expansion * 0.625;
    float d = r - radius - (0.042 + 0.110 * t) * curl;
    float fuel = 1.0 - abs(d + 0.068) / (0.196 - 0.146 * t) + 0.62 * b + 0.42 * tear;
    float wave = smoothstep(-0.16, 0.24, fuel - 0.57 * t);
    float rim = exp2(-abs(d) * 49.0) * (1.0 - smoothstep(0.17, 0.65, t));
    float flash = exp2(-r * r * 21.0) * (1.0 - smoothstep(0.0, 0.35, t));
    float sparks = smoothstep(0.52, 1.13, curl + 0.25 * tear) * exp2(-abs(d + 0.08) * 5.8);
    float heat = wave * (0.19 + 0.36 * fuel) + 0.81 * rim + 1.19 * flash + sparks;
    float mask = (1.0 - smoothstep(0.21, 1.0, t)) * (1.0 - smoothstep(0.80, 0.995, r));
    return Fire(heat, flash + 0.19 * exp2(-d * d * 23.0)) * mask * tint;
}

float4 MissilePS(float4 tint : COLOR0, float2 uv : TEXCOORD0) : COLOR0
{
    // 飞弹小于主火柱；用两层逆向流纹保留可辨认的弹心和断续尾火。
    float x = uv.x, y = uv.y * 2.0 - 1.0;
    float2 p = float2((x - 0.72) * 4.18, y);
    float r = length(p);
    float2 flow = float2(4.1 * x + uTime * 9.2, y * 3.1);
    float a = Noise(flow);
    float b = Noise(flow * 2.7 + float2(a, a + uTime));
    float d = abs(y + 0.21 * a * (1.0 - x));
    float tail = smoothstep(-0.13, 0.13, 0.6 * x - d + 0.27 * a + 0.22 * b)
        * (1.0 - smoothstep(0.70, 0.84, x));
    float heat = 1.02 * exp2(-r * r * 9.0) + 0.50 * exp2(-abs(r - 0.43) * 15.0)
        + tail * (0.21 + 0.40 * x + 0.27 * b);
    float mask = smoothstep(0.0, 0.33, x) * (1.0 - smoothstep(0.90, 1.0, x))
        * (1.0 - smoothstep(0.66, 1.0, abs(y)));
    return Fire(heat, 0.33 * exp2(-r * r * 2.6)) * mask * tint;
}

technique FlamePillar { pass DrawPillar { PixelShader = compile ps_3_0 PillarPS(); } }
technique FlameRing { pass DrawRing { VertexShader = compile vs_3_0 RingVS(); PixelShader = compile ps_3_0 RingPS(); } }
technique FlameBurst { pass DrawBurst { PixelShader = compile ps_3_0 BurstPS(); } }
technique FlameMissile { pass DrawMissile { PixelShader = compile ps_3_0 MissilePS(); } }
