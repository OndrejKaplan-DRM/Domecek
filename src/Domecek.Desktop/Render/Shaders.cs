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

    public const string WorldVs = FaceVertexCommon + @"
flat out ivec4 vMat;     // material, cu, cv, sector
void main() {
    expandFace();
    vMat = ivec4(int(vertexPosition.w + 0.5), int(vertexNormal.x + 0.5), int(vertexNormal.y + 0.5), int(vertexTexCoord.x + 0.5));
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

    public const string WorldFs = @"
#version 330
in vec3 vWorld;
in float vAo;
flat in int vN;
flat in int vFlags;
flat in ivec4 vMat;
uniform sampler2D texture0;   // material atlas
uniform sampler2D texture1;   // material table (atlas rectangles of the current animation frame)
uniform sampler2D texture2;   // sector light levels
" + LightCommon + @"
void main() {
    int mat = vMat.x;
    vec4 rect = texelFetch(texture1, ivec2(mat % 256, mat / 256), 0);
    ivec2 cell = ivec2(rect.x + mod(float(vMat.y), rect.z), rect.y + mod(float(vMat.z), rect.w));
    vec4 albedo = texelFetch(texture0, cell, 0);
    int sec = vMat.w;
    float level = texelFetch(texture2, ivec2(sec % 256, sec / 256), 0).r * 255.0;
    if (vN < 2) level += 16.0; else if (vN > 3) level -= 16.0;     // Doom's fake contrast
    level += extraLight;
    float dist = length(vWorld - camPos);
    float b = doomLight(clamp(level, 0.0, 255.0), dist);
    if (lightAmp > 0.5) b = 1.0;
    if (albedo.a < 0.9) b = max(b, 1.0);                            // light fixtures glow
    bool liquid = (vFlags & 1) != 0;
    if (liquid) b = max(b * (0.9 + 0.1 * sin(time * 2.7 + (vWorld.x - vWorld.z) * 0.05)), 0.3);
    vec3 c = albedo.rgb * (b * vAo + dynamicLight(vWorld, NN[vN]));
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
" + LightCommon + @"
float hash(vec2 p) { return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }
void main() {
    float dist = length(vWorld - camPos);
    float lv = level + extraLight;
    if (vN < 2) lv += 8.0; else if (vN == 3) lv -= 24.0;
    float b = doomLight(clamp(lv, 0.0, 255.0), dist);
    if (lightAmp > 0.5 || fullBright > 0.5) b = 1.0;
    vec3 nrm = normalize(mat3(matModel) * NN[vN]);
    float shade = vN == 2 ? 1.0 : vN == 3 ? 0.7 : 0.9;
    vec3 c = vColor * (b * vAo * shade + dynamicLight(vWorld, nrm));
    if (fuzz > 0.5) {
        // Doom's spectre shimmer: a sparse, darkened, flickering cloud.
        if (hash(floor(gl_FragCoord.xy / 2.0) + floor(time * 30.0)) < 0.45) discard;
        c = c * 0.25;
    }
    finalColor = vec4(c, forceSharp > 0.5 ? 0.5 : cocAlpha(dist));
}
";

    public const string SkyVs = FaceVertexCommon + @"
void main() { expandFace(); }
";

    public const string SkyFs = @"
#version 330
in vec3 vWorld;
in float vAo;
flat in int vN;
flat in int vFlags;
uniform sampler2D texture0;
uniform vec3 camPos;
uniform vec2 skySize;
out vec4 finalColor;
void main() {
    vec3 d = normalize(vWorld - camPos);
    float ang = atan(-d.z, d.x);                       // map angle (render Z = −map y)
    float u = -degrees(ang) * (256.0 / 90.0) / skySize.x;
    float el = degrees(asin(clamp(d.y, -1.0, 1.0)));
    float row = skySize.y * 0.82 - el * (skySize.y / 56.0);
    float v = clamp(row, 0.5, skySize.y - 0.5) / skySize.y;
    vec3 c = texture(texture0, vec2(u, v)).rgb;
    finalColor = vec4(c, 1.0);                          // the sky is far: fully in the far blur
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
