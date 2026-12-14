// 凯风快晴：脚尖月牙与飞踢彗星。颜色跟随本次技能焰色，输出预乘 Alpha。
float4x4 uTransform;
float uTime;
float3 uDarkColor;
float3 uLightColor;
struct TrailVertex { float4 Position:POSITION0; float4 Color:COLOR0; float2 UV:TEXCOORD0; };
struct TrailPixel { float4 Position:POSITION0; float4 Color:COLOR0; float4 UV:TEXCOORD0; };
TrailPixel TrailVS(TrailVertex input)
{
    TrailPixel output;
    output.Position=mul(float4(input.Position.xyz,1),uTransform);
    output.Color=input.Color;
    // 内、外圈的弧长不同，按近似旋踢半径加权，防止火纹在相邻三角形间来回折返。
    float offset = input.UV.y;
    float width = offset < 0.0 ? -offset / 0.90 : offset / 1.10;
    float radius = max(1.0, 50.0 + offset);
    output.UV = float4(input.UV.x * radius, offset, radius, width);
    return output;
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

float4 TrailPS(TrailPixel input) : COLOR0
{
    float u = input.UV.x / input.UV.z, v = 0.45 + 0.5 * input.UV.y / max(input.UV.w, 0.01);
    float life = saturate(input.Color.a);
    // u 以世界路径弧长计量，不因旧点出队而跳变。v 从月牙内侧指向外侧。
    float2 flow = float2(u * 6.4 + v * 3.2 + uTime * 3.4, v * 4.6 - uTime * 4.7);
    float a = Noise(flow);
    float b = Noise(flow * 2.13 + float2(a, 0.7 * a + uTime));
    float2 eddy = flow * float2(3.6, 2.8) + float2(1.2 * b, a - v * 2.1);
    float tear = Noise(eddy);
    float fine = Noise(eddy * 2.08 + float2(v * 11.0 + tear, b));
    float curl = 0.85 * a + 0.5 * b + 0.32 * tear;
    float d = v - 0.32 - 0.027 * b;
    float aa = clamp(fwidth(v) * 0.53, 0.005, 0.052);
    float edge = 1.0 - smoothstep(0.041 - aa, 0.063 + aa, abs(d));
    float hair = exp2(-abs(d + 0.105 + 0.022 * curl) * 74.0);
    float fuel = 1.0 - abs(d - 0.094 - 0.105 * curl) * 4.6 + 0.56 * tear + 0.38 * fine;
    float plume = smoothstep(0.12, 0.88, curl + 0.5 * fine - 0.80 * d) * smoothstep(0.02, 0.26, d);
    float body = smoothstep(-0.20, 0.23, fuel);
    float heat = 0.96 * edge + 0.57 * hair + body * (0.14 + 0.42 * fuel) + 0.66 * plume;
    float erosion = smoothstep(0.04, 0.47, life + 0.21 * curl + 0.17 * edge - 0.21 * d);
    float mask = smoothstep(0.0, 0.14, v) * (1.0 - smoothstep(0.76, 1.0, v));
    float halo = exp2(-d * d * 22.0) * (0.24 + 0.07 * a);
    return Fire(heat, halo) * (erosion * mask * smoothstep(0.0, 0.25, life));
}

float4 DivePS(float4 tint : COLOR0, float2 uv : TEXCOORD0) : COLOR0
{
    // 脚尖固定在 x=0.79，包住落脚点的弧形火头和两侧反卷的长尾分别计算。
    float x = uv.x, y = uv.y * 2.0 - 1.0;
    float2 flow = float2(x * 6.7 + uTime * 6.6 + abs(y) * 1.3, y * 4.8);
    float a = Noise(flow);
    float b = Noise(flow * 1.92 + float2(0.83 * a, 0.63 * a + uTime));
    float2 eddy = flow * float2(3.1, 3.7) + float2(1.25 * b, 1.35 * a);
    float tear = Noise(eddy);
    float fine = Noise(eddy * 2.18 + float2(tear, 1.3 * b));
    float curl = 0.78 * a + 0.57 * b + 0.30 * tear;
    float nose = max(0.0, x - 0.74) / 0.193;
    float width = sqrt(saturate(1.0 - nose * nose)) * (0.13 + 0.49 * smoothstep(0.04, 0.75, x));
    float d = abs(y + (1.0 - x) * (0.13 * a + 0.035 * b));
    float head = smoothstep(0.43, 0.88, x);
    float ridge = d - width * (0.84 + (0.11 - 0.09 * head) * curl);
    float bow = exp2(-abs(ridge) * 24.0) * head;
    float body = 1.0 - d / max(width, 0.04) + (0.82 * curl + 0.43 * tear + 0.33 * fine) * (1.0 - 0.78 * head);
    float fuel = smoothstep(-0.11, 0.21, body + x * 0.64 - 0.56);
    float strands = exp2(-abs(ridge - 0.105 - 0.06 * b) * 33.0) * smoothstep(0.12, 0.7, a + x);
    float2 toe = float2((x - 0.791) * 4.3, y);
    float flash = exp2(-dot(toe, toe) * 23.0);
    float heat = (0.13 + 0.39 * body + 0.11 * head) * fuel + 0.91 * bow + 0.52 * strands + 0.57 * flash;
    float halo = exp2(-d * d * 4.7) * (0.1 + 0.29 * head) + 0.21 * flash;
    float mask = smoothstep(0.0, 0.26, x) * (1.0 - smoothstep(0.931, 0.954, x + 0.31 * d * d))
        * (1.0 - smoothstep(0.70, 0.99, abs(y)));
    return Fire(heat, halo) * mask * tint;
}

technique FlameTrail { pass DrawTrail { VertexShader=compile vs_3_0 TrailVS(); PixelShader=compile ps_3_0 TrailPS(); } }
technique DiveFlame { pass DrawDive { PixelShader=compile ps_3_0 DivePS(); } }
