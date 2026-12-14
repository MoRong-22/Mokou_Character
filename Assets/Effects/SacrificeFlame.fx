// 舍身之反射的聚焰、反击与舍身击的轨迹共用灌注色。
float uTime;
float uProgress;
float3 uDarkColor = float3(0.65, 0.06, 0.01);
float3 uLightColor = float3(1.0, 0.72, 0.20);
float4x4 uTransform;
float DashNoise(float2 p);
float4 Fire(float heat, float glow);

// 受击时两道短焰向碰撞中心回卷，随原有两帧/三帧聚拢。
float4 ChargePS(float4 tint : COLOR0, float2 uv : TEXCOORD0) : COLOR0
{
    float2 p = uv * 2.0 - 1.0;
    float r = length(p), t = saturate(uProgress);
    float2 dir = p / max(r, 0.03);
    float n = DashNoise(dir * 3.4 + r * 2.0 - uTime * 10.0);
    float phase = t * 1.48 + n * 0.28;
    float band = abs(dot(dir, float2(cos(phase), sin(phase))));
    float d = r - (0.81 - 0.53 * t) + n * 0.06 - band * 0.19;
    float arc = (1.0 - smoothstep(0.02, 0.16, abs(d))) * (1.0 - smoothstep(0.5, 1.0, band));
    float core = (1.0 - smoothstep(0.01, 0.22, r)) * t * t;
    return Fire(max(core, arc), arc * 0.33 + core * 0.2) * (1.0 - smoothstep(0.83, 1.0, r)) * tint;
}

float4 BoltPS(float4 tint : COLOR0, float2 uv : TEXCOORD0) : COLOR0
{
    float x = uv.x, y = uv.y * 2.0 - 1.0;
    float2 flow = float2(x * 4.3 - uTime * 8.7, y * 3.5);
    float swell = DashNoise(flow), tip = DashNoise(flow * 2.5 + swell * 0.81);
    float ash = DashNoise(flow * 5.2 + tip * 0.54);
    float n = swell * 0.54 + tip * 0.31 + ash * 0.15;
    float d = abs(y + n * 0.27);
    float edge = x + d * d * 0.26 - 0.12 * n;
    float front = 1.0 - smoothstep(0.83, 1.0, edge);
    float body = (0.23 + x * 0.48 + 0.36 * n) * front - d;
    float flame = smoothstep(-0.08, 0.56, body) * (0.92 + 0.17 * tip);
    float jet = (1.0 - smoothstep(0.0, 0.125, d)) * (1.0 - smoothstep(0.68, 0.99, x));
    float fork = (1.0 - smoothstep(0.007, 0.087, abs(d - x * 0.77 - 0.11 * tip))) * front;
    float heat = max(flame + jet * 0.49, fork * (0.74 + n * 0.51));
    float fade = smoothstep(0.0, 0.20, x) * (1.0 - smoothstep(0.94, 1.0, x)) * (1.0 - smoothstep(0.81, 1.0, abs(y)));
    float glow = 0.24 * front * (1.0 - smoothstep(0.10, 0.44 + x * 0.68, d - n * 0.25));
    return Fire(heat, glow) * fade * tint;
}
struct RibbonVertex { float4 Position : POSITION0; float4 Color : COLOR0; float2 UV : TEXCOORD0; };
RibbonVertex RibbonVS(RibbonVertex input)
{
    RibbonVertex output;
    output.Position = mul(float4(input.Position.xyz, 1.0), uTransform);
    output.Color = input.Color;
    output.UV = input.UV;
    return output;
}
// 与火爪相同的四角插值噪声。每层沿着气流错开，全部在像素着色器生成。
float DashNoise(float2 p)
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

// 舍身击：火羽沿经过的位置逐片脱落。UV.x 是累计路程 / 96，淡出时不追随角色。
float4 RibbonPS(RibbonVertex input) : COLOR0
{
    float x = input.UV.x, y = input.UV.y * 2.0 - 1.0;
    float age = 1.0 - input.Color.a;
    float head = input.Color.r * 255.0, tail = input.Color.g * 255.0;
    float fade = smoothstep(2.0, 17.0, head) * smoothstep(0.0, 13.0, tail)
               * (1.0 - smoothstep(0.76, 1.0, abs(y)));
    float peel = smoothstep(5.0, 114.0, head);
    float2 p = float2(x * 3.5, y * 5.3);
    float curl = DashNoise(p + float2(0.0, uTime * 2.7));
    float fray = DashNoise(p * 2.35 + float2(curl * 0.34, uTime * 4.9));
    float n = curl * 0.68 + fray * 0.32;
    // 前后两片火羽错开，弧线离开身体后向外舒展，中心不画连续亮带。
    float bend = y + 0.16 * n + 0.10 * sin(x * 6.0 + uTime * 1.5);
    float reach = head + 22.0 * n;
    float upper = abs(bend + 0.42 - 0.24 * sin(peel * 3.8 + 0.28));
    float lower = abs(bend - 0.35 + 0.20 * sin(peel * 4.6 - 0.94));
    float arc = max((0.14 - upper) * 5.8 - smoothstep(50.0, 128.0, reach),
                    (0.11 - lower) * 6.7 - smoothstep(30.0, 94.0, reach));
    float quill = smoothstep(-0.32, 1.12, arc + n * 0.68 - age * 0.9);
    // 每格留一粒余烬，位置随路程固定，随年龄向两边散开。
    float2 cell = float2(x * 6.2, y * 5.0);
    cell.x += floor(cell.y) * 0.618;
    float2 id = floor(cell);
    float2 seed = frac(dot(id, float2(0.217, 0.731)) + float2(0.134, 0.562));
    seed = frac(seed * (seed + 31.74));
    float2 q = frac(cell) - 0.5;
    q.x -= (seed.x - 0.5) * 0.24;
    q.y -= (seed.y - 0.5) * 0.20 + sign(y) * (age - 0.34) * 0.40;
    q.y += q.x * (seed.y - 0.5) * 1.0;
    float speck = abs(q.x) * 0.62 + abs(q.y);
    float sparks = (1.0 - smoothstep(0.015, 0.10 + seed.y * 0.12, speck))
                 * smoothstep(0.42, 0.87, seed.x) * smoothstep(8.0, 44.0, head);
    float scatter = (1.0 - smoothstep(61.0, 212.0, head)) * (1.0 - smoothstep(0.17, 0.69, age));
    float glow = max(0.0, arc + 0.82) * 0.19;
    return Fire(max(quill, sparks * 0.90), glow) * (fade * scatter);
}

technique Charge { pass DrawCharge { PixelShader = compile ps_3_0 ChargePS(); } }
technique Firebolt { pass DrawFirebolt { PixelShader = compile ps_3_0 BoltPS(); } }
technique DashRibbon { pass DrawRibbon { VertexShader = compile vs_3_0 RibbonVS(); PixelShader = compile ps_3_0 RibbonPS(); } }
