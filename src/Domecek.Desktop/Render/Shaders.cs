namespace Domecek.Desktop.Render;

/// <summary>GLSL 330 sources. Faces are instanced: one instance per face, six vertices built from gl_VertexID.</summary>
internal static class Shaders
{
    // Shared face expansion: attribute names match raylib's default locations 0, 1, 2.
    private const string FaceVertexCommon = @"
#version 330
in vec4 vertexPosition;   // cell x, y, z, a
in vec2 vertexTexCoord;   // b, reserved
in vec4 vertexNormal;     // cu, cv, normal + 8*flags, packed AO
uniform mat4 mvp;
uniform mat4 matModel;
uniform vec3 origin;
uniform float cellSize;
uniform vec3 offset;
const vec3 N[6] = vec3[6](vec3(1,0,0), vec3(-1,0,0), vec3(0,1,0), vec3(0,-1,0), vec3(0,0,1), vec3(0,0,-1));
const vec3 U[6] = vec3[6](vec3(0,0,-1), vec3(0,0,1), vec3(1,0,0), vec3(1,0,0), vec3(1,0,0), vec3(-1,0,0));
const vec3 V[6] = vec3[6](vec3(0,1,0), vec3(0,1,0), vec3(0,0,-1), vec3(0,0,1), vec3(0,1,0), vec3(0,1,0));
const vec2 C[4] = vec2[4](vec2(0,0), vec2(1,0), vec2(1,1), vec2(0,1));
const int TA[6] = int[6](0,1,2, 0,2,3);
const int TB[6] = int[6](1,2,3, 1,3,0);
const float AOL[4] = float[4](0.50, 0.68, 0.84, 1.0);
out vec3 vWorld;
out float vAo;
flat out int vN;
flat out int vFlags;
vec3 expandFace() {
    int nf = int(vertexNormal.z + 0.5);
    int n = nf & 7;
    int ao = int(vertexNormal.w + 0.5);
    int a0 = ao & 3, a1 = (ao >> 2) & 3, a2 = (ao >> 4) & 3, a3 = (ao >> 6) & 3;
    bool flip = (a0 + a2) < (a1 + a3);
    int corner = flip ? TB[gl_VertexID] : TA[gl_VertexID];
    vec3 cube = origin + vec3(vertexPosition.x * cellSize, vertexPosition.z * cellSize, -(vertexPosition.y + 1.0) * cellSize);
    vec3 center = cube + cellSize * (vec3(0.5) + N[n] * 0.5);
    vec2 c = C[corner];
    vec3 p = center + cellSize * ((c.x - 0.5) * U[n] + (c.y - 0.5) * V[n]) + offset;
    int ac = corner == 0 ? a0 : corner == 1 ? a1 : corner == 2 ? a2 : a3;
    vAo = AOL[ac];
    vN = n;
    vFlags = nf >> 3;
    vec4 w = matModel * vec4(p, 1.0);
    vWorld = w.xyz;
    gl_Position = mvp * vec4(p, 1.0);
    return p;
}
";

    public const string ModelVs = FaceVertexCommon + @"
flat out vec3 vColor;
void main() {
    expandFace();
    float a = vertexPosition.w;
    vColor = vec3(mod(a, 256.0), floor(a / 256.0), vertexTexCoord.x) / 255.0;
}
";

    // Light, dynamic lights and depth-of-field encoding shared by world and model fragments.
    private const string LightCommon = @"
uniform vec3 camPos;
uniform float time;
uniform float extraLight;
uniform float lightAmp;
uniform vec4 dlPos[16];
uniform vec4 dlCol[16];
uniform int dlCount;
uniform vec4 dof;          // near sharp, near max blur, far sharp, far max blur (map units)
uniform mat4 matModel;
const vec3 NN[6] = vec3[6](vec3(1,0,0), vec3(-1,0,0), vec3(0,1,0), vec3(0,-1,0), vec3(0,0,1), vec3(0,0,-1));
out vec4 finalColor;

float doomLight(float level, float dist) {
    float startmap = 60.0 - level * 60.0 / 255.0;
    float idx = clamp(startmap - 1280.0 / max(dist, 1.0), 0.0, 31.0);
    return 1.0 - idx / 32.0;
}
vec3 dynamicLight(vec3 pos, vec3 nrm) {
    vec3 sum = vec3(0.0);
    for (int i = 0; i < dlCount; i++) {
        vec3 L = dlPos[i].xyz - pos;
        float d = length(L);
        float r = dlPos[i].w;
        if (d < r) {
            float att = 1.0 - d / r;
            att = att * sqrt(att);
            float ndl = max(dot(nrm, L / max(d, 0.001)), 0.0) * 0.75 + 0.25;
            sum += dlCol[i].rgb * att * ndl;
        }
    }
    return sum;
}
float cocAlpha(float dist) {
    float nearB = clamp((dof.x - dist) / max(dof.x - dof.y, 1.0), 0.0, 1.0);
    float farB = clamp((dist - dof.z) / max(dof.w - dof.z, 1.0), 0.0, 1.0);
    return 0.5 + 0.5 * farB - 0.5 * nearB;
}
";

    public const string SurfaceVs = @"
#version 330
in vec3 aPos;
in vec2 aUv;
in vec3 aT;
in vec3 aB;
in vec3 aN;
in vec4 aRect;
in vec4 aParam;
in vec4 aBounds;
uniform mat4 mvp;
out vec3 vWorld;
out vec2 vUv;
flat out vec3 vT;
flat out vec3 vB;
flat out vec3 vN;
flat out vec4 vRect;
flat out vec4 vParam;
flat out vec4 vBounds;
void main() {
    vWorld = aPos; vUv = aUv; vT = aT; vB = aB; vN = aN; vRect = aRect; vParam = aParam; vBounds = aBounds;
    gl_Position = mvp * vec4(aPos, 1.0);
}
";

    /// <summary>
    /// Walls, floors and ceilings as micro-voxels: every texel is 6 × 6 voxels (one voxel ≈ 0.5 cm).
    /// The view ray is traced through the voxel columns of the surface (a 2D DDA in texture space,
    /// carving at most 6 voxels deep), so relief has real depth, parallax, side faces and occlusion.
    /// Colours are dithered between neighbouring texels per voxel; far away, where a voxel is smaller
    /// than a pixel, the surface falls back to a filtered texture.
    /// </summary>
    public const string SurfaceFs = @"
#version 330
in vec3 vWorld;
in vec2 vUv;
flat in vec3 vT;
flat in vec3 vB;
flat in vec3 vN;
flat in vec4 vRect;
flat in vec4 vParam;
flat in vec4 vBounds;
uniform sampler2D texture0;
uniform sampler2D texture1;   // noise: r white, g smooth (~3 voxels), b smooth (~9 voxels), a white
uniform vec2 atlasSize;
uniform float maxSteps;       // surface detail: 0 flat, 16 medium, 40 full
" + LightCommon + @"
const float S = 6.0;
vec2 wrapTex(vec2 p) { return vRect.xy + mod(p, vRect.zw); }
vec4 noiseAt(ivec2 c) { return texelFetch(texture1, c & ivec2(255), 0); }
float grainOf(vec4 nz) { return 0.5 * nz.r + 0.3 * nz.g + 0.2 * nz.b - 0.5; }
float heightAt(ivec2 c, float D) {
    vec2 p = (vec2(c) + 0.5) / S;
    if (p.x < vBounds.x || p.x > vBounds.y || p.y < vBounds.z || p.y > vBounds.w) return 0.0;
    float h = textureLod(texture0, wrapTex(p) / atlasSize, 0.0).a * D;
    h += grainOf(noiseAt(c)) * 0.3 * D;
    return clamp(floor(D - h + 0.5), 0.0, D);
}
vec3 fetchT(vec2 t) { return texelFetch(texture0, ivec2(wrapTex(t + 0.5)), 0).rgb; }
// Catmull-Rom between texels, clamped to the four nearest (no ringing), plus fine grain per voxel.
vec3 albedoAt(ivec2 c, float D) {
    vec2 p = (vec2(c) + 0.5) / S - 0.5;
    vec2 i0 = floor(p);
    vec2 f = p - i0;
    vec2 f2 = f * f, f3 = f2 * f;
    vec2 w0 = (-f3 + 2.0 * f2 - f) * 0.5, w1 = (3.0 * f3 - 5.0 * f2 + 2.0) * 0.5;
    vec2 w2 = (-3.0 * f3 + 4.0 * f2 + f) * 0.5, w3 = (f3 - f2) * 0.5;
    vec3 sum = vec3(0.0), lo = vec3(1.0), hi = vec3(0.0);
    for (int j = 0; j < 4; j++) {
        float wy = j == 0 ? w0.y : j == 1 ? w1.y : j == 2 ? w2.y : w3.y;
        for (int i = 0; i < 4; i++) {
            float wx = i == 0 ? w0.x : i == 1 ? w1.x : i == 2 ? w2.x : w3.x;
            vec3 t = fetchT(i0 + vec2(i - 1, j - 1));
            sum += t * wx * wy;
            if ((i == 1 || i == 2) && (j == 1 || j == 2)) { lo = min(lo, t); hi = max(hi, t); }
        }
    }
    vec3 col = clamp(sum, lo, hi);
    float detail = 0.08 + 0.015 * D;
    return col * (1.0 + 2.0 * detail * grainOf(noiseAt(c + ivec2(97, 41))));
}
void main() {
    float D = maxSteps < 0.5 ? 0.0 : vParam.x;
    int flags = int(vParam.y + 0.5);
    float level = vParam.z;
    bool masked = (flags & 1) != 0, liquid = (flags & 2) != 0, emissive = (flags & 4) != 0;
    vec3 V = normalize(vWorld - camPos);
    vec2 uv = vUv;
    if (liquid) uv += vec2(sin(time * 1.3 + uv.y * 0.09), cos(time * 1.1 + uv.x * 0.08)) * 1.5;
    vec2 fw = fwidth(uv);
    float footprint = max(max(fw.x, fw.y), 1e-5);
    float vox = footprint * S;
    vec3 n = vN;
    vec3 pos = vWorld;
    vec3 albedo;
    float ao = 1.0;
    if (masked) {
        ivec2 c = ivec2(floor(uv * S));
        float a = textureLod(texture0, wrapTex((vec2(c) + 0.5) / S) / atlasSize, 0.0).a;
        if (a < 0.5) discard;
        albedo = vox > 1.6 ? textureLod(texture0, wrapTex(uv) / atlasSize, max(log2(footprint), 0.0)).rgb : albedoAt(c, 2.0);
    } else {
        vec3 farC = vec3(0.0);
        float farW = smoothstep(0.8, 1.6, vox);
        if (D < 0.5) farW = vox > 1.0 ? 1.0 : 0.0;
        if (farW > 0.0) farC = textureLod(texture0, wrapTex(uv) / atlasSize, max(log2(footprint), 0.0)).rgb;
        if (farW < 1.0) {
            vec3 nearC;
            float hz = 0.0;
            if (D < 0.5) {
                nearC = albedoAt(ivec2(floor(uv * S)), D);
            } else {
                vec3 dt = vec3(dot(V, vT), dot(V, vB), -dot(V, vN));
                dt.z = max(dt.z, 0.03);
                vec2 P = uv * S;
                ivec2 cell = ivec2(floor(P));
                ivec2 st = ivec2(dt.x >= 0.0 ? 1 : -1, dt.y >= 0.0 ? 1 : -1);
                vec2 tDelta = 1.0 / max(abs(dt.xy), vec2(1e-5));
                vec2 fr = P - vec2(cell);
                vec2 tMax = vec2(st.x > 0 ? 1.0 - fr.x : fr.x, st.y > 0 ? 1.0 - fr.y : fr.y) * tDelta;
                float t = 0.0;
                int axis = -1;
                bool side = false;
                for (int i = 0; i < 40; i++) {
                    float h = heightAt(cell, D);
                    float tExit = min(tMax.x, tMax.y);
                    if (tExit * dt.z >= h || float(i) >= maxSteps - 1.0) {
                        if (axis >= 0 && t * dt.z >= h) { side = true; hz = t * dt.z; }
                        else { hz = h; t = h / dt.z; }
                        break;
                    }
                    if (tMax.x < tMax.y) { t = tMax.x; tMax.x += tDelta.x; cell.x += st.x; axis = 0; }
                    else { t = tMax.y; tMax.y += tDelta.y; cell.y += st.y; axis = 1; }
                }
                if (side) n = axis == 0 ? -float(st.x) * vT : -float(st.y) * vB;
                pos = vWorld + V * (t / S);
                nearC = albedoAt(cell, D);
                ao = (1.0 - 0.07 * hz) * (side ? 0.9 : 1.0);
            }
            albedo = mix(nearC, farC, farW);
            ao = mix(ao, 1.0 - 0.035 * D, farW);
        } else {
            albedo = farC;
            ao = 1.0 - 0.035 * D;
        }
    }
    float dist = length(pos - camPos);
    float b = doomLight(clamp(level + extraLight, 0.0, 255.0), dist);
    if (lightAmp > 0.5) b = 1.0;
    float key = 0.84 + 0.22 * dot(n, vec3(0.33, 0.85, 0.41));
    if (emissive && dot(albedo, vec3(0.299, 0.587, 0.114)) > 0.6) { b = 1.0; key = 1.0; ao = 1.0; }
    if (liquid) b = max(b * (0.9 + 0.1 * sin(time * 2.7 + (pos.x - pos.z) * 0.05)), 0.3);
    vec3 c = albedo * (b * key * ao + dynamicLight(pos, n));
    finalColor = vec4(c, cocAlpha(dist));
}
";

    public const string ModelFs = @"
#version 330
in vec3 vWorld;
in float vAo;
flat in int vN;
flat in int vFlags;
flat in vec3 vColor;
uniform float level;        // sector light of the thing
uniform float fullBright;
uniform float fuzz;
uniform float forceSharp;
uniform vec4 tint;          // blood on corpses: colour, amount
" + LightCommon + @"
float hash(vec2 p) { return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }
void main() {
    float dist = length(vWorld - camPos);
    float b = doomLight(clamp(level + extraLight, 0.0, 255.0), dist);
    if (lightAmp > 0.5 || fullBright > 0.5) b = 1.0;
    vec3 nrm = normalize(mat3(matModel) * NN[vN]);
    float key = 0.8 + 0.26 * dot(nrm, vec3(0.33, 0.85, 0.41));
    vec3 col = vColor;
    if (tint.a > 0.0) col = mix(col, tint.rgb * (0.35 + dot(col, vec3(0.5, 0.3, 0.2))), tint.a);
    vec3 c = col * (b * vAo * key + dynamicLight(vWorld, nrm));
    if ((vFlags & 1) != 0) c = max(c, col * 1.05);
    if (fuzz > 0.5) {
        // Spectre shimmer: a sparse, darkened, flickering cloud.
        if (hash(floor(gl_FragCoord.xy / 2.0) + floor(time * 30.0)) < 0.45) discard;
        c = c * 0.25;
    }
    finalColor = vec4(c, forceSharp > 0.5 ? 0.5 : cocAlpha(dist));
}
";

    /// <summary>The sky behind everything: a full-screen pass reconstructing the view ray per pixel.</summary>
    public const string SkyFs = @"
#version 330
in vec2 fragTexCoord;
in vec4 fragColor;
uniform sampler2D texture0;
uniform mat4 invVP;
uniform vec2 viewSize;
uniform vec3 camPos;
uniform vec2 skySize;
out vec4 finalColor;
void main() {
    vec2 ndc = gl_FragCoord.xy / viewSize * 2.0 - 1.0;
    vec4 w = invVP * vec4(ndc, 1.0, 1.0);
    vec3 d = normalize(w.xyz / w.w - camPos);
    float ang = atan(-d.z, d.x);
    float u = -degrees(ang) * (256.0 / 90.0) / skySize.x;
    float el = degrees(asin(clamp(d.y, -1.0, 1.0)));
    float row = skySize.y * 0.82 - el * (skySize.y / 56.0);
    float v = clamp(row, 0.5, skySize.y - 0.5) / skySize.y;
    finalColor = vec4(texture(texture0, vec2(u, v)).rgb, 1.0);
}
";

    public const string BillboardVs = @"
#version 330
in vec3 vertexPosition;
in vec2 vertexTexCoord;
in vec4 vertexColor;
uniform mat4 mvp;
out vec2 fragTexCoord;
out vec4 fragColor;
out vec3 vWorld;
void main() {
    fragTexCoord = vertexTexCoord;
    fragColor = vertexColor;
    vWorld = vertexPosition;
    gl_Position = mvp * vec4(vertexPosition, 1.0);
}
";

    public const string BillboardFs = @"
#version 330
in vec2 fragTexCoord;
in vec4 fragColor;
in vec3 vWorld;
uniform sampler2D texture0;
uniform vec3 camPos;
uniform vec4 dof;
out vec4 finalColor;
void main() {
    vec4 t = texture(texture0, fragTexCoord);
    if (t.a < 0.5) discard;
    float dist = length(vWorld - camPos);
    float nearB = clamp((dof.x - dist) / max(dof.x - dof.y, 1.0), 0.0, 1.0);
    float farB = clamp((dist - dof.z) / max(dof.w - dof.z, 1.0), 0.0, 1.0);
    finalColor = vec4(t.rgb * fragColor.rgb, 0.5 + 0.5 * farB - 0.5 * nearB);
}
";

    /// <summary>Depth of field from the circle of confusion stored in alpha, then tints, invulnerability, vignette.</summary>
    public const string PostFs = @"
#version 330
in vec2 fragTexCoord;
in vec4 fragColor;
uniform sampler2D texture0;
uniform vec2 texel;
uniform float dofOn;
uniform float extraBlur;
uniform float maxRadius;
uniform vec4 tint;
uniform float inverse;
uniform float dim;
uniform float keepAlpha;
out vec4 finalColor;
const vec2 DISC[16] = vec2[16](
    vec2( 0.000,  0.250), vec2(-0.354, -0.354), vec2( 0.500,  0.000), vec2(-0.177,  0.427),
    vec2(-0.433, -0.250), vec2( 0.612, -0.354), vec2( 0.000, -0.707), vec2(-0.750,  0.000),
    vec2( 0.530,  0.530), vec2(-0.306,  0.739), vec2(-0.612, -0.612), vec2( 0.866,  0.250),
    vec2( 0.250, -0.900), vec2(-0.950,  0.300), vec2( 0.700,  0.700), vec2( 0.000,  1.000));
float cocOf(float a) { return abs(a - 0.5) * 2.0; }
void main() {
    vec4 s = texture(texture0, fragTexCoord);
    vec3 c = s.rgb;
    float alpha = keepAlpha > 0.5 ? clamp(s.a * 2.0, 0.0, 1.0) : 1.0;
    if (dofOn > 0.5) {
        float coc = clamp(cocOf(s.a) + extraBlur, 0.0, 1.0);
        float radius = coc * maxRadius;
        if (radius > 0.6) {
            vec3 sum = c; float wsum = 1.0;
            for (int i = 0; i < 16; i++) {
                vec4 t = texture(texture0, fragTexCoord + DISC[i] * radius * texel);
                // Taps that are themselves sharp and in front do not bleed into a blurred background.
                float w = clamp(cocOf(t.a) + extraBlur, 0.0, 1.0) * 0.85 + 0.15;
                sum += t.rgb * w; wsum += w;
            }
            c = sum / wsum;
        }
    }
    if (inverse > 0.5) { float g = dot(c, vec3(0.299, 0.587, 0.114)); c = vec3(1.0 - g); }
    c = mix(c, tint.rgb, tint.a);
    c *= 1.0 - dim;
    vec2 q = fragTexCoord - 0.5;
    c *= 1.0 - 0.32 * dot(q, q) * 2.0;
    finalColor = vec4(c, alpha);
}
";
}
