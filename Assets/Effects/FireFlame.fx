float uTime = 0.0;

// 默认橙红色：外围较深，内部较亮。
float3 uDarkColor = float3(0.65, 0.06, 0.01);
float3 uLightColor = float3(1.0, 0.72, 0.20);

float2 uDirection = float2(0.0, -1.0);

// 为每个格点生成固定的伪随机数。
float FireHash(float2 p)
{
    return frac(sin(dot(p, float2(1.1, 1.7))) * 48.53);
}

// 在相邻格点之间平滑插值，得到连续噪声。
float FireNoise(float2 p)
{
    float2 cell = floor(p);
    float2 f = frac(p);

    f = f * f * (3.0 - 2.0 * f);

    float a = FireHash(cell);
    float b = FireHash(cell + float2(1.0, 0.0));
    float c = FireHash(cell + float2(0.0, 1.0));
    float d = FireHash(cell + float2(1.0, 1.0));

    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

float4 FirePS(
float2 uv : TEXCOORD0,
float4 vertexColor : COLOR0) : COLOR0
{
   
    float directionLength = length(uDirection);

    float2 direction = directionLength > 0.001
    ? uDirection / directionLength
    : float2(0.0, -1.0);

    float2 sideways = float2(-direction.y, direction.x);
    float2 p = uv - float2(0.5, 0.5);

    float x = dot(p, sideways);

    
    float height = (dot(p, direction) + 0.42) / 0.84;
    float h = saturate(height);

    
    float2 flow = float2(x * 8.0, height * 5.0 - uTime * 2.0);

    float noise = FireNoise(flow) * 0.65;
    noise += FireNoise(flow * 2.03 + float2(3.1, 1.7)) * 0.35;

    
    x += (noise - 0.5) * 0.12 * h;

    
    float halfWidth = lerp(0.28, 0.035, h);
    float body = 1.0 - abs(x) / halfWidth;

   
    float strength = saturate(
    body - h * 0.55 + (noise - 0.5) * 0.85
    );

    float alpha = smoothstep(0.08, 0.25, strength);

    // 根部在绘制区域边缘之前自然淡出，避免火焰被矩形底边硬切掉。
    // 两侧稍微抬高，并沿用流动噪声，使底部呈轻微起伏的圆弧。
    float rootCurve = (x / 0.28) * (x / 0.28) * 0.08;
    float rootFade = smoothstep(-0.06, 0.14,
        height - rootCurve + (noise - 0.5) * 0.04);
    alpha *= rootFade;

    
    float heat = smoothstep(0.15, 0.95, strength);
    float3 color = lerp(uDarkColor, uLightColor, heat);

    
    return float4(color * alpha, alpha) * vertexColor;
}

    technique BasicFire
{
        pass FirePass
    {
        PixelShader = compile ps_3_0 FirePS();
    }
}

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

// 鸟狙：喙尖、翼根和鸟身都以弹幕中心为轴，尾羽朝局部 -X 流动。
float4 FirebirdPS(float2 uv : TEXCOORD0, float4 tint : COLOR0) : COLOR0
{
    float x = (0.82 - uv.x) * 3.4;
    float y = uv.y * 2.0 - 1.0;
    float beat = 0.5 + 0.5 * sin(uTime * 29.0 - x * 1.4);
    float2 flow = float2(x * 2.6 - uTime * 9.0, y * 5.4);
    float n = Noise(flow);
    float detail = Noise(flow * 2.6 + float2(n, uTime * 1.2));
    float w = 0.67 * n + 0.33 * detail;
    float d = abs(y + w * (0.03 + saturate(x) * 0.078));
    float wing = d / (0.58 + 0.38 * beat);
    float edge = x - (0.79 * wing * wing - 0.045 + 0.095 * w);
    float fingers = 0.5 + 0.5 * cos(wing * 23.0 - edge * 8.0 + n * 0.85);
    float feather = 1.0 - smoothstep(0.58, 1.06, wing + edge * 0.35 + w * 0.08);
    float fan = smoothstep(-0.12, 0.04, edge) * feather
              * (1.0 - smoothstep(0.04, 0.61, edge - 0.25 * fingers + 0.13 * detail));
    float head = length(float2((x + 0.17) * 0.69, y + 0.028));
    float bill = smoothstep(-0.54, -0.18, x) * (1.0 - smoothstep(0.0, 0.085, abs(y))) * (1.0 - step(0.0, x));
    // 连发的间隔是 56 像素，长尾在下一只火鸟的喙前化开。
    float fall = 1.0 - smoothstep(0.0, 1.89, x);
    float wake = smoothstep(-0.31, 0.12, x) * fall;
    float shaft = 1.0 - smoothstep(0.015, 0.065 + fall * 0.18, d + w * 0.060);
    float fork = 1.0 - smoothstep(0.008, 0.084, abs(d - 0.12 - 0.12 * fall + 0.10 * w));
    float quill = max(shaft, fork * (0.52 + 0.42 * n)) * wake;
    float heat = max(max(1.0 - smoothstep(0.022, 0.192, head), bill),
        max(quill * 1.22, fan * (0.55 + 0.35 * fingers + 0.20 * w)));
    float fade = smoothstep(0.0, 0.09, uv.x) * (1.0 - smoothstep(0.95, 1.0, uv.x)) * (1.0 - smoothstep(0.85, 1.0, abs(y)));
    fade *= 1.0 - smoothstep(1.04, 1.68, x + w * 0.18);
    return Fire(heat, 0.29 * (fan + quill)) * tint * fade;
}

// 符纸本体按场景光单独绘制。飞行时有一条贴着纸尾的细焰，贴敌转为向上窜起的火苗。
float4 SealTrailPS(float2 uv : TEXCOORD0, float4 tint : COLOR0) : COLOR0
{
    float x = uv.x, y = uv.y * 2.0 - 1.0;
    float2 p = float2(x * 3.5 + uTime * 7.0, y * 3.0);
    float n = Noise(p), f = Noise(p * 2.4 + n);
    float d = abs(y + n * 0.32 + f * 0.11);
    float w = (0.07 + x * 0.62) * (1.0 - smoothstep(0.58, 0.99, x));
    float fade = smoothstep(0.03, 0.53, x + n * 0.08) * smoothstep(0.0, 0.09, x)
        * (1.0 - smoothstep(0.76, 0.97, x)) * (1.0 - smoothstep(0.75, 1.0, abs(y)));
    float heat = smoothstep(-0.1, 0.47, w - d + n * 0.13 + f * 0.08);
    return Fire(heat, heat * 0.18) * fade * tint;
}

float4 SealBurnPS(float2 uv : TEXCOORD0, float4 tint : COLOR0) : COLOR0
{
    float x = uv.x * 2.0 - 1.0, h = 1.0 - uv.y;
    float2 p = float2(x * 3.1, h * 3.0 - uTime * 4.9);
    float n = Noise(p), f = Noise(p * 2.57 + n * 0.7);
    float d = abs(x + h * (0.41 * n + 0.13 * f));
    float body = 0.68 - 0.52 * h - d + n * 0.21 + f * 0.15;
    float heat = smoothstep(-0.07, 0.55, body) * (1.0 - smoothstep(0.35, 0.92, h - n * 0.24));
    float fade = smoothstep(0.05, 0.32, h) * (1.0 - smoothstep(0.82, 1.0, max(h, abs(x))));
    return Fire(heat, 0.29 * heat) * fade * tint;
}
technique Firebird { pass Bird { PixelShader = compile ps_3_0 FirebirdPS(); } }
technique SealTrail { pass Trail { PixelShader = compile ps_3_0 SealTrailPS(); } }
technique SealBurn { pass Burn { PixelShader = compile ps_3_0 SealBurnPS(); } }
