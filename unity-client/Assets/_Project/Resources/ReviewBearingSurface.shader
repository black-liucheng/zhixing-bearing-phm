Shader "Zhixing/Review Bearing Surface"
{
    Properties
    {
        _Color ("Steel color", Color) = (0.54,0.57,0.60,1)
        _Axis ("Local axle direction", Vector) = (1,0,0,0)
        _RadialU ("Local radial direction", Vector) = (0,1,0,0)
        _RadialV ("Local radial perpendicular", Vector) = (0,0,1,0)
        _Center ("Local mesh center", Vector) = (0,0,0,0)
        _Radii ("Half dimensions along the three axes", Vector) = (1,1,1,0)
        _Mode ("Surface cue type", Float) = 0
        _Selection ("Selected part", Float) = 0
        _Confirmed ("Revealed cue", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            float4 _Color, _Axis, _RadialU, _RadialV, _Center, _Radii;
            float _Mode, _Selection, _Confirmed;

            struct Input
            {
                float4 screen : SV_POSITION;
                float3 meshLocal : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                float3 worldPosition : TEXCOORD2;
            };

            struct Wear
            {
                float depth;
                float rim;
                float matte;
                float heat;
            };

            Input vert(appdata_base vertex)
            {
                Input output;
                output.screen = UnityObjectToClipPos(vertex.vertex);
                output.meshLocal = vertex.vertex.xyz;
                output.worldNormal = UnityObjectToWorldNormal(vertex.normal);
                output.worldPosition = mul(unity_ObjectToWorld, vertex.vertex).xyz;
                return output;
            }

            float hash(float2 cell)
            {
                float3 value = frac(float3(cell.xyx) * 0.1031);
                value += dot(value, value.yzx + 33.33);
                return frac((value.x + value.y) * value.z);
            }

            float grain(float2 coord)
            {
                float2 cell = floor(coord);
                float2 blend = frac(coord);
                blend = blend * blend * (3 - 2 * blend);
                return lerp(
                    lerp(hash(cell), hash(cell + float2(1, 0)), blend.x),
                    lerp(hash(cell + float2(0, 1)), hash(cell + float2(1, 1)), blend.x), blend.y);
            }

            float softEdge(float distance)
            {
                float pixel = max(0.001, fwidth(distance) * 0.65);
                return 1 - smoothstep(-pixel, pixel, distance);
            }

            // A small raceway spall, tapered in the direction of rolling.
            Wear racewaySpall(float angle, float axial, float bore)
            {
                Wear wear = (Wear)0;
                float2 lane = float2((angle + 2.18) / 0.30, (axial - 0.37) / 0.34);
                float taper = lerp(0.62, 1.35, saturate((lane.x + 0.78) * 0.52));
                float outline = abs(lane.y + lane.x * 0.16) * taper + abs(lane.x);
                outline += 0.17 * (grain(lane * 11) - 0.48) + 0.07 * (grain(lane * 27) - 0.46);
                float chip = length((lane - float2(1.12, -0.22)) * float2(5.2, 4.7));
                float distance = min(outline - 1, (chip - 1) * 0.20);
                float bed = softEdge(distance) * bore;
                float ledge = softEdge(distance - 0.065) * bore - bed;
                float facets = grain(lane * 19) * 0.65 + grain(lane * 53) * 0.35;
                wear.depth = bed * lerp(0.35, 0.84, smoothstep(0.16, 0.84, facets));
                wear.matte = bed;
                wear.rim = saturate(ledge) * smoothstep(0.30, 0.77, facets) * 0.63;
                return wear;
            }

            // One fracture crosses the end shoulder and continues into the bore.
            Wear innerFracture(float angle, float axial, float radius, float bore)
            {
                Wear wear = (Wear)0;
                float endFace = smoothstep(0.82, 0.97, axial);
                float run = axial + (radius - 0.58) * 1.65;
                float bend = (grain(float2(run * 8, 4.1)) - 0.5) * 0.077;
                float split = angle + 2.21 - (run - 0.8) * 0.13 - bend;
                float gap = lerp(0.008, 0.019, grain(float2(run * 12, 8.2)));
                float reach = smoothstep(-0.34, -0.07, run) * max(bore, endFace);
                float recess = reach * softEdge(abs(split) - gap);
                float edge = reach * softEdge(abs(split - gap * 0.80) - gap * 1.18);
                wear.depth = recess * 0.96;
                wear.matte = recess;
                wear.rim = 0.26 * saturate(edge - recess * 0.74);
                return wear;
            }

            // Interrupted concentric scoring around the contact zone of the roller end.
            Wear rollerScoring(float angle, float axial, float radius)
            {
                Wear wear = (Wear)0;
                float endFace = smoothstep(0.86, 0.98, axial);
                float patch = smoothstep(0.43, 0.52, radius) * (1 - smoothstep(0.88, 0.98, radius));
                float sector = smoothstep(-0.82, 0.56, cos(angle - 0.88));
                float contact = endFace * patch * sector;
                float groove = radius + (grain(float2(angle * 7, radius * 18)) - 0.5) * 0.037;
                float trackWidth = 0.009 + grain(float2(angle * 5, radius * 6)) * 0.016;
                float fine = softEdge(abs(groove - 0.63) - trackWidth * 0.54) *
                    smoothstep(0.44, 0.92, cos(angle - 0.44));
                float second = softEdge(abs(groove - 0.73) - trackWidth * 0.80) *
                    smoothstep(0.27, 0.95, cos(angle - 1.48));
                float mainScore = softEdge(abs(groove - 0.84) - trackWidth * 1.23);
                float scores = saturate(fine * 0.62 + second * 0.86 + mainScore);
                float scuff = grain(float2(radius * 90, angle * 13));
                float scuffedTrack = smoothstep(0.61, 0.75, radius) * (1 - smoothstep(0.87, 0.94, radius));
                wear.depth = contact * (0.85 * scores + 0.24 * scuffedTrack * scuff);
                wear.rim = contact * (1 - scores) * smoothstep(0.38, 0.9, scuff) * 0.24;
                wear.matte = contact * 0.88;
                wear.heat = contact * 0.45 * lerp(0.72, 1, grain(float2(angle * 2, radius * 8)));
                return wear;
            }

            float3 recessedNormal(float3 n, float3 position, float height)
            {
                float3 across = cross(ddy(position), n);
                float3 down = cross(n, ddx(position));
                float determinant = dot(ddx(position), across);
                float3 slope = across * ddx(height) + down * ddy(height);
                return normalize(n - slope * (sign(determinant) / max(1e-10, abs(determinant))));
            }

            float4 frag(Input input) : SV_Target
            {
                float3 local = input.meshLocal - _Center.xyz;
                float axial = dot(local, _Axis.xyz) / _Radii.x;
                float2 radial = float2(dot(local, _RadialU.xyz) / _Radii.y, dot(local, _RadialV.xyz) / _Radii.z);
                float radius = length(radial);
                float angle = atan2(radial.y, radial.x);
                float3 axialNormal = normalize(UnityObjectToWorldNormal(_Axis.xyz));
                float3 radialNormal = radius > 0.001 ?
                    UnityObjectToWorldNormal(_RadialU.xyz * radial.x + _RadialV.xyz * radial.y) : float3(0, 0, 0);
                float3 normal = normalize(input.worldNormal);
                float radialFacing = dot(normal, radialNormal);
                float axialFacing = dot(normal, axialNormal);
                float bore = smoothstep(0.10, 0.59, -radialFacing);

                // Replace faceted cylinder normals while keeping shoulder and chamfer normals.
                if (abs(radialFacing) > 0.35)
                    normal = normalize(axialFacing * axialNormal + sign(radialFacing) *
                        sqrt(saturate(1 - axialFacing * axialFacing)) * radialNormal);

                Wear wear = (Wear)0;
                if (_Mode > 2.5) wear = rollerScoring(angle, axial, radius);
                else if (_Mode > 1.5) wear = innerFracture(angle, axial, radius, bore);
                else if (_Mode > 0.5) wear = racewaySpall(angle, axial, bore);

                float cut = lerp(axial, radius, smoothstep(0.53, 0.90, abs(axialFacing)));
                float lathe = grain(float2(cut * 134, angle * 1.8));
                float micro = grain(float2(cut * 391, 5.2 * angle));
                float polish = 0.86 + 0.15 * lathe + 0.066 * micro;
                float3 eye = normalize(_WorldSpaceCameraPos - input.worldPosition);
                float3 key = normalize(eye + float3(0.12, 1.05, -0.72));
                float3 fill = normalize(eye + float3(-0.06, -0.55, 0.70));
                normal = recessedNormal(normal, input.worldPosition, -wear.depth * (_Mode < 1.5 ? 0.00053 : 0.00012));

                float diffuse = saturate(dot(normal, key));
                float reflection = max(pow(saturate(dot(normal, normalize(key + eye))), 14),
                    0.48 * pow(saturate(dot(normal, normalize(fill + eye))), 12));
                float3 steel = lerp(_Color.rgb, float3(0.47, 0.68, 0.73), 0.14 * _Selection) * polish;
                float3 worn = _Mode > 1.5 ? float3(0.10, 0.098, 0.091) : float3(0.14, 0.13, 0.12);
                float3 baseColor = lerp(steel, float3(0.42, 0.37, 0.31), wear.heat * 0.58);
                baseColor = lerp(baseColor, worn, saturate(wear.depth));
                baseColor = lerp(baseColor, float3(0.82, 0.77, 0.69), wear.rim * (0.56 + 0.23 * _Confirmed));
                // Broad workshop softboxes reflected across the turned steel.
                float3 ray = reflect(-eye, normal);
                float band = abs(ray.y - 0.28 * ray.z);
                float softbox = 1 - smoothstep(.06, .22, abs(band-.54));
                float bounce = 1 - smoothstep(.025,.12,abs(ray.z+.42));
                float gloss = (0.37 * reflection + 0.31 * softbox + 0.14 * bounce) * (1 - wear.matte * 0.9);
                float shade = (0.17 + diffuse * 0.68 + 0.13 * saturate(dot(normal, fill))) * (1-.18*bore);
                // Subtle grinding marks and edge catches never replace the existing fault mask.
                float3 env = reflect(-eye,normal);
                float edge = pow(1-saturate(dot(normal,eye)),3);
                float narrow = 1-smoothstep(.008,.051,abs(env.y+.33*env.x-.28));
                float ground = 1-smoothstep(.015,.18,abs(env.z-.15));
                float endZone = smoothstep(.88,.985,abs(axial));
                float clean = (1-saturate(1.5*wear.depth))*(1-.8*wear.matte);
                float3 light = gloss * float3(.83,.94,1) * polish;
                light += clean*(.13*narrow+.034*ground+.082*edge)*float3(.9,.96,1);
                float3 body = baseColor * shade * lerp(.96,1.08,endZone);
                return float4(body + light, 1);
            }
            ENDCG
        }
    }
    FallBack "Standard"
}
