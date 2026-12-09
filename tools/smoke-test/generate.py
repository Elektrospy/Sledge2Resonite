#!/usr/bin/env python3
"""Writes the Sledge2Resonite in-game smoke test set into ./sample-set (no dependencies, deterministic).

Every texture is a tiny uncompressed BGRA8888 VTF (version 7.2) made here, so the set needs no game content.
Drop files from sample-set/materials/... onto Resonite and compare with CHECKLIST.md.
Usage: python3 generate.py
"""
import math
import os
import struct

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "sample-set")
FOLDER = "sledge-smoke"

FLAG_CLAMPS, FLAG_CLAMPT, FLAG_NORMAL, FLAG_NOMIP, FLAG_NOLOD = 0x4, 0x8, 0x80, 0x100, 0x200
FLAG_SSBUMP = 0x08000000
FORMAT_BGRA8888 = 12
FORMAT_RGBA16161616F, FORMAT_RGB323232F = 24, 28
FLAG_ENVMAP = 0x4000


def write_vtf(path, width, height, frames, flags=0):
    """frames: list of bytes, each width*height*4 in BGRA order, rows from the top."""
    for frame in frames:
        assert len(frame) == width * height * 4
    header = struct.pack(
        "<4sIIIHHIHH4x3f4xfiBiBBH",
        b"VTF\0", 7, 2, 80, width, height, flags | FLAG_NOMIP | FLAG_NOLOD, len(frames), 0,
        0.5, 0.5, 0.5, 1.0, FORMAT_BGRA8888, 1, -1, 0, 0, 1,
    )
    header = header.ljust(80, b"\0")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(header)
        for frame in frames:
            f.write(frame)


def image(width, height, pixel):
    """pixel(x, y) -> (r, g, b, a) in 0..255."""
    data = bytearray()
    for y in range(height):
        for x in range(width):
            r, g, b, a = pixel(x, y)
            data += bytes((b & 255, g & 255, r & 255, a & 255))
    return bytes(data)


def clamp8(v):
    return max(0, min(255, int(round(v))))


def checker(x, y, size=64):
    cell = 8
    base = 235 if ((x // cell) + (y // cell)) % 2 == 0 else 140
    if y < 8:
        return (230, 30, 30, 255)      # red band along the TOP edge
    if x < 8:
        return (30, 60, 230, 255)      # blue band along the LEFT edge
    return (base, base, base, 255)


def normal_pixel(nx, ny, nz):
    """A tangent space normal as DirectX style RGB (green up is +, flipped by the importer)."""
    return (clamp8((nx * 0.5 + 0.5) * 255), clamp8((ny * 0.5 + 0.5) * 255), clamp8((nz * 0.5 + 0.5) * 255), 255)


def waves(x, y, size, phase=0.0):
    h = lambda xx, yy: math.sin((xx / size) * 4 * math.pi + phase) * 0.5 + math.sin((yy / size) * 6 * math.pi - phase) * 0.5
    dx = (h(x + 1, y) - h(x - 1, y)) * 1.5
    dy = (h(x, y + 1) - h(x, y - 1)) * 1.5
    length = math.sqrt(dx * dx + dy * dy + 1)
    return normal_pixel(-dx / length, -dy / length, 1 / length)


def make_textures():
    root = os.path.join(OUT, "materials", FOLDER)

    write_vtf(os.path.join(root, "s_checker.vtf"), 64, 64, [image(64, 64, checker)])

    def alpha_checker(x, y):
        r, g, b, _ = checker(x, y)
        return (r, g, b, 255 if ((x // 16) + (y // 16)) % 2 == 0 else 0)
    write_vtf(os.path.join(root, "s_alphatest.vtf"), 64, 64, [image(64, 64, alpha_checker)])

    write_vtf(os.path.join(root, "s_normal.vtf"), 64, 64, [image(64, 64, lambda x, y: waves(x, y, 64))], FLAG_NORMAL)
    write_vtf(os.path.join(root, "s_ssbump.vtf"), 64, 64,
              [image(64, 64, lambda x, y: (clamp8(128 + 90 * math.sin(x / 8)), clamp8(128 + 90 * math.sin(y / 8)), 200, 255))],
              FLAG_SSBUMP)

    def flare_frame(i):
        def pixel(x, y):
            cx = 4 + i * 3
            d = math.hypot(x - cx, y - 16)
            v = clamp8(255 - d * 40)
            return (v, clamp8(v * (0.4 + 0.07 * i)), clamp8(v * (1 - 0.1 * i)), v)
        return image(32, 32, pixel)
    write_vtf(os.path.join(root, "s_flare.vtf"), 32, 32, [flare_frame(i) for i in range(8)])

    write_vtf(os.path.join(root, "s_lit_anim.vtf"), 32, 32,
              [image(32, 32, lambda x, y, i=i: (255 if (x // 4) == i * 4 // 4 else 40, 60 + i * 25, 255 - i * 30, 255)) for i in range(8)])

    write_vtf(os.path.join(root, "s_water_normal.vtf"), 64, 64,
              [image(64, 64, lambda x, y, i=i: waves(x, y, 64, i * math.pi / 4)) for i in range(8)], FLAG_NORMAL)

    write_vtf(os.path.join(root, "s_detail.vtf"), 32, 32,
              [image(32, 32, lambda x, y: (255, 255, 255, 255) if (x // 4 + y // 4) % 2 == 0 else (110, 110, 110, 255))])
    write_vtf(os.path.join(root, "s_base_plain.vtf"), 32, 32, [image(32, 32, lambda x, y: (190, 150, 100, 255))])

    # rope: stripes along one axis, and a normal map with ridges so the missing relief of the old unlit conversion shows
    write_vtf(os.path.join(root, "s_rope.vtf"), 16, 64,
              [image(16, 64, lambda x, y: (170, 120, 70, 255) if (y // 4) % 2 == 0 else (90, 60, 30, 255))])
    def rope_normal(x, y):
        slope = math.sin((y / 4) * math.pi) * 0.9
        length = math.sqrt(slope * slope + 1)
        return normal_pixel(0, slope / length, 1 / length)
    write_vtf(os.path.join(root, "s_rope_normal.vtf"), 16, 64, [image(16, 64, rope_normal)], FLAG_NORMAL)

    # eyes: iris (rings), cornea (a dome as a normal map) and an occlusion map
    def iris(x, y):
        d = math.hypot(x - 32, y - 32)
        if d < 8:
            return (10, 10, 10, 255)
        if d < 24:
            return (40, clamp8(110 + 70 * math.sin(d)), 200, 255)
        return (235, 235, 235, 255)
    write_vtf(os.path.join(root, "s_iris.vtf"), 64, 64, [image(64, 64, iris)])
    def cornea(x, y):
        dx, dy = (x - 32) / 32, (y - 32) / 32
        r2 = dx * dx + dy * dy
        if r2 >= 1:
            return normal_pixel(0, 0, 1)
        z = math.sqrt(1 - r2)
        return normal_pixel(dx * 0.6, dy * 0.6, z)
    write_vtf(os.path.join(root, "s_cornea.vtf"), 64, 64, [image(64, 64, cornea)], FLAG_NORMAL)
    write_vtf(os.path.join(root, "s_eye_ao.vtf"), 64, 64,
              [image(64, 64, lambda x, y: (lambda v: (v, v, v, 255))(clamp8(255 - 200 * (math.hypot(x - 32, y - 32) / 45) ** 3)))])

    # sky: one distinct color per face, a white band along the top edge and a black band along the left edge of every image,
    # so rotation and mirroring of a face show up
    faces = {"ft": (230, 40, 40), "bk": (40, 200, 220), "lf": (40, 210, 60), "rt": (230, 200, 40), "up": (180, 60, 220), "dn": (120, 120, 120)}
    for key, (r, g, b) in faces.items():
        def pixel(x, y, r=r, g=g, b=b):
            if y < 12:
                return (255, 255, 255, 255)
            if x < 12:
                return (0, 0, 0, 255)
            shade = 0.6 + 0.4 * (y / 128)
            return (clamp8(r * shade), clamp8(g * shade), clamp8(b * shade), 255)
        write_vtf(os.path.join(OUT, "materials", "skybox", f"smokesky{key}.vtf"), 128, 128, [image(128, 128, pixel)])


def write_text(relative, text):
    path = os.path.join(OUT, relative)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", newline="\n") as f:
        f.write(text)


def make_materials():
    m = lambda name: f"materials/{FOLDER}/{name}.vmt"
    t = lambda name: f"{FOLDER}/{name}"

    write_text(m("s01_checker"), f'''"VertexLitGeneric"
{{
	"$basetexture" "{t("s_checker")}"
}}
''')
    write_text(m("s02_transform"), f'''"VertexLitGeneric"
{{
	"$basetexture" "{t("s_checker")}"
	"$basetexturetransform" "center .5 .5 scale 1 1 rotate 0 translate 0 0.25"
}}
''')
    write_text(m("s03_alphatest"), f'''"VertexLitGeneric"
{{
	"$basetexture" "{t("s_alphatest")}"
	"$alphatest" 1
	"$nocull" 1
}}
''')
    write_text(m("s04_ssbump"), f'''"LightmappedGeneric"
{{
	"$basetexture" "{t("s_base_plain")}"
	"$bumpmap" "{t("s_ssbump")}"
	"$ssbump" 1
}}
''')
    write_text(m("s05_flare_unlit"), f'''"UnlitGeneric"
{{
	"$basetexture" "{t("s_flare")}"
	"$additive" 1
	"$vertexcolor" 1
	"Proxies"
	{{
		"AnimatedTexture"
		{{
			"animatedTextureVar" "$basetexture"
			"animatedTextureFrameNumVar" "$frame"
			"animatedTextureFrameRate" 8
		}}
	}}
}}
''')
    write_text(m("s06_lit_animated"), f'''"VertexLitGeneric"
{{
	"$basetexture" "{t("s_lit_anim")}"
	"$basetexturetransform" "center .5 .5 scale 3 3 rotate 0 translate 0 0"
	"Proxies"
	{{
		"AnimatedTexture"
		{{
			"animatedTextureVar" "$basetexture"
			"animatedTextureFrameNumVar" "$frame"
			"animatedTextureFrameRate" 4
		}}
	}}
}}
''')
    write_text(m("s07_refract"), f'''"Refract"
{{
	"$normalmap" "{t("s_normal")}"
	"$refracttint" "[0.9 1 1]"
	"$refractamount" 0.1
}}
''')
    write_text(m("s08_water"), f'''"Water"
{{
	"$normalmap" "{t("s_water_normal")}"
	"$fogcolor" "{{ 20 80 90 }}"
	"$abovewater" 1
	"Proxies"
	{{
		"AnimatedTexture"
		{{
			"animatedTextureVar" "$normalmap"
			"animatedTextureFrameNumVar" "$bumpframe"
			"animatedTextureFrameRate" 10
		}}
	}}
}}
''')
    write_text(m("s09_cable"), f'''"Cable"
{{
	"$basetexture" "{t("s_rope")}"
	"$bumpmap" "{t("s_rope_normal")}"
}}
''')
    write_text(m("s10_eyes"), f'''"EyeRefract"
{{
	"$iris" "{t("s_iris")}"
	"$corneatexture" "{t("s_cornea")}"
	"$ambientoccltexture" "{t("s_eye_ao")}"
	"$dilation" 0.5
	"$eyeballradius" 0.5
}}
''')
    write_text(m("s11_teeth"), f'''"Teeth"
{{
	"$basetexture" "{t("s_base_plain")}"
	"$illumfactor" 1.5
}}
''')
    write_text(m("s12_detail"), f'''"VertexLitGeneric"
{{
	"$basetexture" "{t("s_base_plain")}"
	"$detail" "{t("s_detail")}"
	"$detailscale" "[4 4]"
	"$detailblendfactor" 1
	"$detailtexturetransform" "center 0 0 scale 2 2 rotate 0 translate 0 0"
}}
''')
    # stage 13: detail blend modes. Only mode 0 (and 7, approximated) use the detail slot.
    write_text(m("f01_detail_mode0"), f'''"VertexLitGeneric"
{{
\t"$basetexture" "{t("s_base_plain")}"
\t"$detail" "{t("s_detail")}"
\t"$detailscale" "[4 4]"
\t"$detailblendmode" 0
\t"$detailblendfactor" 1
}}
''')
    write_text(m("f02_detail_additive"), f'''"VertexLitGeneric"
{{
\t"$basetexture" "{t("s_base_plain")}"
\t"$detail" "{t("s_detail")}"
\t"$detailscale" "[4 4]"
\t"$detailblendmode" 1
\t"$nocull" 1
}}
''')
    write_text(m("f03_detail_factor_tint"), f'''"VertexLitGeneric"
{{
\t"$basetexture" "{t("s_base_plain")}"
\t"$detail" "{t("s_detail")}"
\t"$detailscale" "[4 4]"
\t"$detailblendmode" 0
\t"$detailblendfactor" 0.5
\t"$detailtint" "[1 0.5 0.5]"
}}
''')
    # stage 14: proxies. Constant ones are folded, time driven ones are reported.
    write_text(m("f04_proxy_fold"), f'''"VertexLitGeneric"
{{
\t"$basetexture" "{t("s_base_plain")}"
\t"$basecolor" "[1 0.4 0.4]"
\tProxies
\t{{
\t\tMultiply
\t\t{{
\t\t\tsrcVar1 "$basecolor"
\t\t\tsrcVar2 0.5
\t\t\tresultVar "$color"
\t\t}}
\t}}
}}
''')
    write_text(m("f05_proxy_sine"), f'''"VertexLitGeneric"
{{
\t"$basetexture" "{t("s_base_plain")}"
\t"$alpha" 0.6
\t"$translucent" 1
\tProxies
\t{{
\t\tSine
\t\t{{
\t\t\tsineperiod 2
\t\t\tsinemin 0.2
\t\t\tsinemax 1
\t\t\tresultVar "$alpha"
\t\t}}
\t}}
}}
''')
    write_text(m("s13_specular_tint"), f'''"VertexLitGeneric"
{{
	"$basetexture" "{t("s_alphatest")}"
	"$color" "[1 0.4 0.4]"
	"$phong" 1
	"$phongexponent" 20
	"$phongboost" 2
	"$basemapalphaphongmask" 1
}}
''')
    for key in ("bk", "dn", "ft", "lf", "rt", "up"):
        write_text(f"materials/skybox/smokesky{key}.vmt", f'''"UnlitGeneric"
{{
	"$basetexture" "skybox/smokesky{key}"
	"$nofog" 1
	"$ignorez" 1
}}
''')


def make_lut():
    # A 32x32x32 RGB lut (98304 bytes): a plain ramp that tints toward red, so a wrong import is obvious.
    data = bytearray()
    for b in range(32):
        for g in range(32):
            for r in range(32):
                data += bytes((clamp8(r * 8.2), clamp8(g * 8.2 * 0.6), clamp8(b * 8.2 * 0.6)))
    assert len(data) == 32 * 32 * 32 * 3
    path = os.path.join(OUT, "lut", "smoke_tint.raw")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(data)


def write_vtf_raw(path, width, height, chunks, fmt, flags=0, faces=1, depth=1):
    """One mip level. chunks: the image data in file order (frame, face, slice), already encoded in fmt."""
    header = struct.pack(
        "<4sIIIHHIHH4x3f4xfiBiBBH",
        b"VTF\0", 7, 2, 80, width, height, flags | FLAG_NOMIP | FLAG_NOLOD, 1, 0xFFFF if faces == 6 else 0,
        0.5, 0.5, 0.5, 1.0, fmt, 1, -1, 0, 0, depth,
    )
    header = header.ljust(80, b"\0")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(header)
        for chunk in chunks:
            f.write(chunk)


def float_image(width, height, pixel, encode):
    """pixel(x, y) -> (r, g, b, a) floats; encode(values) -> bytes of one pixel."""
    data = bytearray()
    for y in range(height):
        for x in range(width):
            data += encode(pixel(x, y))
    return bytes(data)


def half4(v):
    return struct.pack("<4e", *[min(65504.0, max(0.0, c)) for c in v])


def float3(v):
    return struct.pack("<3f", v[0], v[1], v[2])


def make_formats():
    """HDR, cubemap and volume textures (stage 12). Dropped as single files from sample-set/formats."""
    root = os.path.join(OUT, "formats")

    # A gray ramp from 0 to 1 on the left half, then 1 to 8 on the right half (overbright). Red band on top, blue on the left.
    def ramp(x, y):
        if y < 8:
            return (1.0, 0.0, 0.0, 1.0)
        if x < 8:
            return (0.0, 0.0, 1.0, 1.0)
        g = x / 32 if x < 32 else 1 + (x - 32) / 32 * 7
        return (g, g, g, 1.0)
    write_vtf_raw(os.path.join(root, "h01_hdr_half.vtf"), 64, 64, [float_image(64, 64, ramp, half4)], FORMAT_RGBA16161616F)
    write_vtf_raw(os.path.join(root, "h02_hdr_float32.vtf"), 64, 64, [float_image(64, 64, ramp, float3)], FORMAT_RGB323232F)

    # compressed HDR: BGRA8888 with an exponent in alpha (rgb / 255 * alpha / 255 * 16), recognised by the name ending in "hdr"
    compressed = image(64, 64, lambda x, y: (x * 4, x * 4, x * 4, 128))
    write_vtf_raw(os.path.join(root, "h03_compressed.hdr.vtf"), 64, 64, [compressed], FORMAT_BGRA8888)

    # cubemap, faces in the order of the file format: right, left, back, front, up, down. Same colors and bands as the sky.
    colors = {"rt": (230, 200, 40), "lf": (40, 210, 60), "bk": (40, 200, 220), "ft": (230, 40, 40), "up": (180, 60, 220), "dn": (120, 120, 120)}
    order = ["rt", "lf", "bk", "ft", "up", "dn"]

    def face_color(key, x, y, size=64):
        r, g, b = colors[key]
        if y < 6:
            return (255, 255, 255)
        if x < 6:
            return (0, 0, 0)
        shade = 0.6 + 0.4 * (y / size)
        return (r * shade, g * shade, b * shade)
    write_vtf_raw(os.path.join(root, "c01_cubemap.vtf"), 64, 64,
                  [image(64, 64, lambda x, y, k=k: tuple(clamp8(c) for c in face_color(k, x, y)) + (255,)) for k in order],
                  FORMAT_BGRA8888, FLAG_ENVMAP, faces=6)
    write_vtf_raw(os.path.join(root, "c02_cubemap_half.vtf"), 64, 64,
                  [float_image(64, 64, lambda x, y, k=k: tuple(c / 255 * 4 for c in face_color(k, x, y)) + (1.0,), half4) for k in order],
                  FORMAT_RGBA16161616F, FLAG_ENVMAP, faces=6)

    # volume: 16 slices, red grows to the right, green downwards, blue with the slice
    slices = [image(16, 16, lambda x, y, z=z: (x * 17, y * 17, z * 17, 255)) for z in range(16)]
    write_vtf_raw(os.path.join(root, "v01_volume.vtf"), 16, 16, slices, FORMAT_BGRA8888, depth=16)

    # same volume with the channels swapped and inverted: as a colour correction LUT it visibly changes the picture,
    # while v01 is an identity LUT (output equals input), which looks like nothing at all
    changed = [image(16, 16, lambda x, y, z=z: (255 - z * 17, 255 - x * 17, 255 - y * 17, 255)) for z in range(16)]
    write_vtf_raw(os.path.join(root, "v02_volume_lut_changed.vtf"), 16, 16, changed, FORMAT_BGRA8888, depth=16)


if __name__ == "__main__":
    make_textures()
    make_materials()
    make_lut()
    make_formats()
    print("Wrote", OUT)
