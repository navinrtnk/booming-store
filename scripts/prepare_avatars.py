# Copyright (c) 2026 Navin Ratnayake (@navinrtnk). SPDX-License-Identifier: MIT
"""Build standing, skinned glTF patrons from verified CC0 MakeHuman graphics.

Development dependencies: NumPy, SciPy and Pillow. Run fetch_customer.py first. No modeling application
code is used. Garments, skin, hair and eyes share one rest pose and real skin weights.
"""
from collections import defaultdict
from filecmp import cmp
from pathlib import Path
import json
import math
import shutil
import struct
import sys
import zlib
from hashlib import sha256
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy.spatial import cKDTree

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / ".tools/customer-source"
OUTPUT = ROOT / "Assets/Customer/Avatars"
OFFSET = np.array([0, .89, 0])


def read_obj(path):
    vertices, uvs, faces = [], [], []
    group = ""
    for line in path.read_text().splitlines():
        words = line.split()
        if not words:
            continue
        if words[0] == "v":
            vertices.append(tuple(map(float, words[1:4])))
        elif words[0] == "vt":
            uvs.append(tuple(map(float, words[1:3])))
        elif words[0] == "g":
            group = " ".join(words[1:])
        elif words[0] == "f":
            face = [tuple(int(x) - 1 for x in word.split("/")[:2]) for word in words[1:]]
            faces.append((face, group))
    return vertices, uvs, faces


def unit(v):
    return v / max(1e-10, np.linalg.norm(v))


def align(a, b):
    a, b = unit(a), unit(b)
    v, c = np.cross(a, b), np.dot(a, b)
    skew = np.array([[0,-v[2],v[1]], [v[2],0,-v[0]], [-v[1],v[0],0]])
    return np.eye(3) + skew + skew @ skew / max(1e-8, 1+c)


def frame(forward, across):
    f = unit(forward)
    x = unit(across-f*np.dot(across,f))
    return np.column_stack([x, f, np.cross(f,x)])


def subdivide(attributes, uvs, faces):
    """Catmull-Clark geometry and skin-weight interpolation, with separate UV seams."""
    face_values = np.array([attributes[[v for v,_ in f]].mean(0) for f,_ in faces])
    edges, adjacent, neighbors, boundary = defaultdict(list), defaultdict(list), defaultdict(set), defaultdict(list)
    for fi,(face,_) in enumerate(faces):
        for j,(a,_) in enumerate(face):
            b=face[(j+1)%len(face)][0]
            edges[tuple(sorted((a,b)))].append(fi)
            adjacent[a].append(fi)
    for (a,b), attached in edges.items():
        neighbors[a].add(b); neighbors[b].add(a)
        if len(attached)==1: boundary[a].append(b); boundary[b].append(a)
    points=attributes.copy()
    for i, attached in adjacent.items():
        p=attributes[i]
        if len(boundary[i])==2:
            points[i]=(p*6+attributes[boundary[i]].sum(0))/8
        elif len(attached)>=3:
            f=face_values[attached].mean(0)
            r=(p+attributes[list(neighbors[i])].mean(0))*.5
            points[i]=(f+2*r+(len(attached)-3)*p)/len(attached)
    edge_values=[]; edge_ids={}
    for (a,b),attached in edges.items():
        edge_ids[(a,b)]=len(points)+len(edge_values)
        edge_values.append((attributes[a]+attributes[b]+face_values[attached].sum(0))/4
                           if len(attached)==2 else (attributes[a]+attributes[b])*.5)
    center_start=len(points)+len(edge_values)
    points=np.vstack([points,edge_values,face_values])
    texcoords=list(uvs); result=[]
    for fi,(face,group) in enumerate(faces):
        mid=len(texcoords);texcoords.append(np.mean([uvs[t] for _,t in face],0))
        for j,(v,t) in enumerate(face):
            before,after=face[(j-1)%len(face)],face[(j+1)%len(face)]
            ta=len(texcoords);texcoords.append((np.array(uvs[t])+uvs[after[1]])*.5)
            tb=len(texcoords);texcoords.append((np.array(uvs[t])+uvs[before[1]])*.5)
            result.append(([(v,t),(edge_ids[tuple(sorted((v,after[0])))],ta),
                (center_start+fi,mid),(edge_ids[tuple(sorted((before[0],v)))],tb)],group))
    return points,np.array(texcoords),result


def morph(vertices, target, amount):
    for line in (SOURCE / (target + '.target')).read_text().splitlines():
        values = line.split()
        if values and not values[0].startswith('#'):
            vertices[int(values[0])] += np.array(values[1:4], float) * amount


def individual_face(raw, name):
    controls = np.frombuffer(sha256(name.encode()).digest()[:10], dtype=np.uint8).astype(float) / 127.5 - 1
    x, y, z = (raw * .1).T
    head = .45 * np.clip((y - .53) / .065, 0, 1)
    front = np.clip((z + .005) / .070, 0, 1)
    jaw = np.exp(-((y - .615) / .058) ** 2)
    cheek = np.exp(-((y - .704) / .046) ** 2 - ((np.abs(x) - .058) / .026) ** 2)
    chin = np.exp(-((y - .604) / .036) ** 2 - (x / .044) ** 2)
    nose = np.exp(-((y - .694) / .036) ** 2 - (x / .023) ** 2) * np.clip((z - .070) / .045, 0, 1)
    mouth = np.exp(-((y - .650) / .019) ** 2 - (x / .040) ** 2) * front
    raw[:, 0] *= 1 + head * (.16 * controls[0] + .17 * controls[1] * jaw + .16 * controls[2] * cheek
                            + .25 * controls[3] * nose + .16 * controls[4] * mouth)
    raw[:, 1] += 10 * head * (.012 * controls[5] * chin + .006 * controls[6] * nose + .009 * controls[7] * (y - .72) / .12)
    raw[:, 2] += 10 * head * (.017 * controls[8] * nose + front * (.013 * controls[9] * chin + .010 * controls[2] * cheek))


class Avatar:
    def __init__(self, target=None, female=False, blends=(), height=1, exposed_by=None, identity=None):
        self.height = height
        raw,self.uvs,self.faces=read_obj(SOURCE/"base.obj")
        raw=np.array(raw)
        if target:
            morph(raw, target, 1)
        for name, strength in blends:
            morph(raw, name, strength)
        if identity:
            individual_face(raw, identity)
        raw[:, 1] *= height
        self.base=raw*.1
        self.rig=json.loads((SOURCE/"default.mhskel").read_text())
        bones=self.rig["bones"]
        self.names=[]
        def visit(name):
            if name in self.names:return
            if bones[name]["parent"]:visit(bones[name]["parent"])
            self.names.append(name)
        for name in bones:visit(name)
        self.ids={name:i for i,name in enumerate(self.names)}
        self.weights=np.zeros((len(self.base),len(self.names)))
        for name,entries in json.loads((SOURCE/"default_weights.mhw").read_text())["weights"].items():
            for vertex,weight in entries:self.weights[vertex,self.ids[name]]=weight
        self.transforms={}
        def set_transform(names, origin, target, rotation):
            for name in names:self.transforms[name]=(rotation,target-rotation@origin)
        for side,sign in [("L",1),("R",-1)]:
            a,b,c=[self.head(n+"."+side) for n in ["upperarm01","lowerarm01","wrist"]]
            elbow=np.array([sign*.23,1.17-OFFSET[1],.02])
            elbow=a+unit(elbow-a)*np.linalg.norm(b-a)
            wrist=np.array([sign*.24,.94-OFFSET[1],.08])
            wrist=elbow+unit(wrist-elbow)*np.linalg.norm(c-b)
            set_transform(["upperarm01."+side,"upperarm02."+side],a,a,align(b-a,elbow-a))
            set_transform(["lowerarm01."+side,"lowerarm02."+side],b,elbow,align(c-b,wrist-elbow))
            forward=self.tail("finger3-3."+side)-c
            across=self.tail("finger2-3."+side)-self.tail("finger5-3."+side)
            hand=frame(np.array([0,-1,.08]),np.array([-sign,0,0]))@frame(forward,across).T
            set_transform([n for n in self.names if n.endswith("."+side) and
                n.startswith(("wrist","metacarpal","finger"))],c,wrist,hand)
        self.joints=np.array([self.transform(self.head(n),n)+OFFSET for n in self.names])
        covered = set()
        for line in (SOURCE / (exposed_by + '.mhclo')).read_text().split('delete_verts')[-1].splitlines() if exposed_by else []:
            # The clothing proxy's delete section describes the skin under the fabric.
            words = line.split('#')[0].split()
            for i, word in enumerate(words):
                if word == '-' and 0 < i < len(words) - 1 and words[i - 1].isdigit() and words[i + 1].isdigit():
                    covered.update(range(int(words[i - 1]), int(words[i + 1]) + 1))
                elif word.isdigit():
                    covered.add(int(word))
        skin=[]
        for f,g in self.faces:
            if g!="body":continue
            if exposed_by:
                if all(i not in covered for i, _ in f): skin.append((f, g))
                continue
            p=self.base[[i for i,_ in f]]
            head=np.all(p[:,1]>.445) and np.all(np.abs(p[:,0])<.19)
            hands=np.all(np.abs(p[:,0])>.391) and np.all(p[:,1]>.05)
            # Extend covered leg geometry beneath the skirt hem. Cropping at the
            # knee leaves an open gap after the seated pose and subdivision.
            calves=female and np.all(p[:,1]<-.20)
            if head or hands or calves:skin.append((f,g))
        self.skin_faces=skin

    def joint(self,name):return self.base[self.rig["joints"][name]].mean(0)
    def head(self,name):return self.joint(self.rig["bones"][name]["head"])
    def tail(self,name):return self.joint(self.rig["bones"][name]["tail"])
    def transform(self,p,name):
        r,t=self.transforms.get(name,(np.eye(3),np.zeros(3)))
        return r@p+t

    def pose(self,vertices,weights):
        weights=weights.copy();total=weights.sum(1)
        weights/=np.maximum(total[:,None],1e-10)
        result=vertices.copy()
        for name,(r,t) in self.transforms.items():
            influence=weights[:,self.ids[name]]
            affected=influence>0
            local=vertices[affected]
            result[affected]+=(local@r.T+t-local)*influence[affected,None]
        result[total<1e-8]=vertices[total<1e-8]
        return result+OFFSET,weights

    def fitted(self,stem):
        vertices,uvs,faces=read_obj(SOURCE/(stem+".obj"))
        maps=[];scales=np.ones(3);section=""
        for line in (SOURCE/(stem+".mhclo")).read_text().splitlines():
            w=line.split()
            if not w or w[0].startswith("#"):continue
            if w[0] in ["x_scale","y_scale","z_scale"]:
                axis="xyz".index(w[0][0]);scales[axis]=abs(self.base[int(w[1]),axis]-self.base[int(w[2]),axis])/(float(w[3])*.1)
            elif w[0]=="verts":section="verts"
            elif w[0]=="delete_verts":section="delete"
            elif section=="verts" and w[0].isdigit():
                maps.append(([int(w[0])],[1.],np.zeros(3)) if len(w)==1 else
                    ([int(i) for i in w[:3]],list(map(float,w[3:6])),np.array(w[6:9],float)*.1))
        assert len(maps)==len(vertices),(stem,len(maps),len(vertices))
        vertices=np.array([self.base[ids].T@amount+offset*scales for ids,amount,offset in maps])
        weights=np.array([self.weights[ids].T@amount for ids,amount,_ in maps])
        if stem=="high-poly":faces=[(f,g) for f,g in faces if not all(uvs[t][0]>.85 and uvs[t][1]<.15 for _,t in f)]
        return vertices,weights,np.array(uvs),faces


def split_cloth(faces, vertices, level, axis, above):
    return [(face, group) for face, group in faces
            if all((vertices[i, axis] >= level if above else vertices[i, axis] <= level) for i, _ in face)]


def cloth_tint(glb, color, roughness=.85):
    rgb = [int(color[i:i+2], 16) / 255 for i in (0, 2, 4)]
    material = glb.material('Clothing', None, color=[*((v / 12.92 if v < .04045 else ((v + .055) / 1.055) ** 2.4) for v in rgb), 1])
    glb.doc['materials'][material]['pbrMetallicRoughness']['roughnessFactor'] = roughness
    return material


def write_rgb_png(path, pixels):
    height, width, _ = pixels.shape
    def chunk(code, data):
        return struct.pack('>I', len(data)) + code + data + struct.pack('>I', zlib.crc32(code + data))
    raw = b''.join(b'\0' + row.tobytes() for row in pixels)
    png = b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', width, height, 8, 2, 0, 0, 0))
    path.write_bytes(png + chunk(b'IDAT', zlib.compress(raw, 4)) + chunk(b'IEND', b''))


def scalp_texture():
    rng = np.random.default_rng(198)
    x, y = np.meshgrid(np.arange(1024), np.arange(512))
    curl = x + 7 * np.sin(y * .013 + x * .012) + 2 * np.sin(y * .036 - x * .043)
    bundles = 11 * np.sin(curl * .062 + y * .009) + 5 * np.sin(curl * .116 - y * .013)
    strands = 137 + bundles + 5 * np.cos(curl * 1.83) + 4 * np.cos(curl * .40) + 4 * np.cos(curl * 2.51)
    strands += rng.normal(0, 2.2, strands.shape)
    strands -= 18 * np.clip((y - 450) / 60, 0, 1)
    write_rgb_png(OUTPUT.parent / 'scalp_strands.png',
                  np.clip(strands[:, :, None] * np.array([1.01, 1, .98]), 0, 255).astype(np.uint8))
    close_crop = 144 + 6 * np.sin(curl * 2.6 + y * .29) + 5 * np.cos(curl * 1.71 - y * .21)
    close_crop += rng.normal(0, 14, close_crop.shape)
    write_rgb_png(OUTPUT.parent / 'scalp_crop.png', np.repeat(np.uint8(close_crop[:, :, None]), 3, axis=2))


def receding_hair_texture():
    """A textured horseshoe with a soft, diffuse transition across the crown."""
    path = OUTPUT.parent / 'receding_hair.png'
    if path.exists():
        return path.name
    crop = np.asarray(Image.open(OUTPUT.parent / 'scalp_crop.png').convert('RGB'))
    height, width = crop.shape[:2]
    azimuth = np.arange(width)[None, :] * math.tau / (width - 1)
    radius = np.linspace(0, 1, height)[:, None]
    # Keep the rear band high enough to cover the back of the skull. Thin
    # toward the crown and leave the forehead open.
    forward = np.maximum(0, np.cos(azimuth))
    edge = .40 + .63 * forward
    edge += .010 * np.cos(azimuth * 13)
    density = np.clip((radius - edge + .075) / .15, 0, 1)
    front_limit = np.clip((1 - radius) / .18, 0, 1)
    density *= 1 - (1 - front_limit) * forward ** 2
    rng = np.random.default_rng(613)
    scatter = rng.uniform(0, 1, (height, width))
    alpha = np.uint8(np.clip(.50 + (density - scatter) * .88, 0, 1) * 255)
    Image.fromarray(np.dstack((crop, alpha))).save(path)
    return path.name


def clean_scalp(avatar, texture, *, cast=False):
    """Remove the baked hair color from the skin atlas around the upper scalp."""
    prefix = 'matched_scalp_cast_' if cast else 'matched_scalp_'
    output = prefix + texture
    target = OUTPUT.parent / output
    if target.exists():
        return output
    original = Image.open(SOURCE / texture).convert('RGB')
    width, height = original.size
    mask = Image.new('L', original.size)
    draw = ImageDraw.Draw(mask)
    center = avatar.head('head')
    pixels = np.array(original)
    # Use the neck as a fallback when the forehead sample has no valid faces.
    patch = pixels[int(height * .49):int(height * .51), int(width * .665):int(width * .695)]
    tone = np.quantile(patch.reshape(-1, 3), .56, axis=0)
    forehead_uv = []
    for face, group in avatar.faces:
        if group != 'body':
            continue
        points = avatar.base[[i for i, _ in face]] - center
        x, y, z = points.mean(0)
        if abs(x) < .043 and .055 < y < .085 and z > .060:
            forehead_uv.extend(avatar.uvs[t] for _, t in face)
        azimuth = abs(np.arctan2(x, z))
        lower = .043 - .100 * np.clip((azimuth - .50) / 1.97, 0, 1)
        blend = np.clip((y - lower) / .037, 0, 1)
        if blend <= 0:
            continue
        uv = [(avatar.uvs[t][0] * width, (1 - avatar.uvs[t][1]) * height) for _, t in face]
        draw.polygon(uv, fill=int(blend * 248))
    if forehead_uv:
        u, v = np.asarray(forehead_uv).T
        forehead = pixels[((1 - v) * height).astype(int), (u * width).astype(int)]
        tone = np.median(forehead, axis=0)
    # Pad across the disconnected UV island borders before blurring. This keeps
    # the old stubble from appearing as a seam down the center of a shaved head.
    padded = mask.filter(ImageFilter.MaxFilter(25))
    softened = np.asarray(padded.filter(ImageFilter.GaussianBlur(width * .003))) / 255
    detail = pixels.astype(float) - np.asarray(original.filter(ImageFilter.GaussianBlur(width * .007)))
    # Preserve fine skin detail while removing both the warm cast and dark baked hair.
    skin = tone + detail * .14
    result = pixels * (1 - softened[:, :, None]) + skin * softened[:, :, None]
    write_rgb_png(target, np.uint8(np.clip(result, 0, 255)))
    return output


def clean_temples(avatar, texture):
    """Retouch the sideburn pigment on Laura's skin atlas with nearby skin."""
    output = 'clean_temples_' + texture
    path = OUTPUT.parent / output
    if path.exists():
        return output
    original = Image.open(SOURCE / texture).convert('RGB')
    width, height = original.size
    mask = Image.new('L', original.size)
    draw = ImageDraw.Draw(mask)
    center = avatar.head('head')
    samples = []
    for face, group in avatar.faces:
        if group != 'body':
            continue
        x, y, z = (avatar.base[[i for i, _ in face]] - center).mean(0)
        uv = [(avatar.uvs[t][0] * width, (1 - avatar.uvs[t][1]) * height) for _, t in face]
        if .043 < abs(x) < .074 and -.010 < y < .018 and .039 < z < .069:
            samples.extend(uv)
        if abs(x) < .043 or not .002 < y < .078 or not .017 < z < .080:
            continue
        fade = min(1, (y - .002) / .017, (z - .017) / .012, (.080 - z) / .016)
        draw.polygon(uv, fill=round(fade * 255))
    pixels = np.asarray(original, dtype=float)
    x, y = np.asarray(samples, dtype=int).T
    tone = np.median(pixels[y, x], axis=0)
    weight = np.asarray(mask.filter(ImageFilter.GaussianBlur(width * .004)))[:, :, None] / 255
    detail = pixels - np.asarray(original.filter(ImageFilter.GaussianBlur(width * .006)))
    adjusted = pixels * (1 - weight) + (tone + detail * .28) * weight
    write_rgb_png(path, np.uint8(np.clip(adjusted, 0, 255)))
    return output


def fit_scalp(avatar, center, rays):
    scalp_faces = [face for face, group in avatar.faces if group == 'body' and
                   all(avatar.base[i, 1] > center[1] - .065 for i, _ in face)]
    triangles = avatar.base[[(face[0][0], face[i][0], face[i+1][0])
                             for face in scalp_faces for i in range(1, len(face)-1)]]
    a, b, c = triangles.transpose(1, 0, 2)
    ab, ac = b - a, c - a
    t = center - a
    q = np.cross(t, ab)
    depths = []
    for direction in rays:
        p = np.cross(direction, ac)
        determinant = np.sum(ab * p, axis=1)
        valid = np.abs(determinant) > 1e-10
        divide = np.where(valid, determinant, 1)
        u = np.sum(t * p, axis=1) / divide
        v = (q @ direction) / divide
        depth = np.sum(ac * q, axis=1) / divide
        hits = valid & (u >= -1e-6) & (v >= -1e-6) & (u + v <= 1 + 1e-6) & (depth > 0)
        if not hits.any():
            raise ValueError(f'Scalp ray missed fitted head: {direction}')
        depths.append(depth[hits].max())
    return np.array(depths)


def artist_hair_samples(avatar, style):
    """Sample opaque strands from the CC0 hairstyle in the fitted head's space."""
    vertices, _, uvs, faces = avatar.fitted(style)
    atlas = np.asarray(Image.open(SOURCE / (style + '_diffuse.png')).convert('RGBA'))
    triangle_indices = [(v[0], v[t], v[t+1]) for v, _ in faces for t in range(1, len(v) - 1)]
    indices = np.asarray(triangle_indices)
    triangles = vertices[indices[:, :, 0]]
    coordinates = uvs[indices[:, :, 1]]
    barycentric = np.array([(i / 5, j / 5, 1 - (i + j) / 5) for i in range(6) for j in range(6 - i)])
    points = (barycentric @ triangles).reshape(-1, 3)
    uv = (barycentric @ coordinates).reshape(-1, 2)
    width, height = atlas.shape[1], atlas.shape[0]
    i = np.clip((uv[:, 0] * width).astype(int), 0, width - 1)
    j = np.clip(((1 - uv[:, 1]) * height).astype(int), 0, height - 1)
    pixels = atlas[j, i]
    opaque = pixels[:, 3] >= 149
    return points[opaque], pixels[opaque, :3].mean(1)


def shade_hair(positions, samples, tones):
    # The original colors carry the flow and light variation of the strands.
    # Convert to neutral linear modulation so all shades share the roster tint.
    dist, nearest = samples.query(positions, k=7)
    weights = 1 / (dist + .0015) ** 2
    intensity = (tones[nearest] * weights).sum(1) / weights.sum(1)
    midpoint = max(np.quantile(tones, .68), 12)
    values = np.clip(.57 + .39 * (intensity - midpoint) / midpoint, .23, .94)
    return np.column_stack([values, values, values, np.ones(len(values))])


def owner_hair(avatar, glb):
    """Fit the artist-modeled long locks to the owner's head and shoulders."""
    vertices, weights, uv, faces = avatar.fitted('long01')
    head = avatar.head('head')
    relative = vertices - head
    depth = np.clip((-relative[:, 1] - .075) / .34, 0, 1)
    # Shape the outside lengths around the jaw and route the rear lengths
    # behind the shoulder blades. Blend the difference above the collar.
    side = np.clip((np.abs(relative[:, 0]) - .036) / .047, 0, 1)
    left = np.where(relative[:, 0] < 0, 1.0, .38)
    forward = side * left * np.clip((relative[:, 2] + .13) / .125, 0, 1)
    vertices[:, 1] += depth ** 2 * (.145 + .08 * forward + .019 * np.cos(relative[:, 0] * 57))
    vertices[:, 2] += depth ** .75 * (.38 * forward - .057 * (1 - forward))
    vertices[:, 0] += np.sign(relative[:, 0]) * depth * side * (.041 + .010 * np.sin(20 * relative[:, 1]))
    # Keep the dense root above the skin, with clearance at each ear.
    crown = np.clip((relative[:, 1] + .035) / .11, 0, 1)
    around_ear = np.exp(-((relative[:, 1] - .025) / .043) ** 2 - ((relative[:, 2] + .006) / .047) ** 2)
    vertices += (vertices - (head + [0, .04, 0])) * crown[:, None] * .045
    vertices[:, 0] += np.sign(relative[:, 0]) * around_ear * side * .012
    weights *= (1 - crown)[:, None]
    weights[:, avatar.ids['head']] += crown
    material = glb.material('FlowingHair', copy_texture('long01_diffuse.png'), alpha=True)
    glb.doc['materials'][material]['alphaCutoff'] = .32
    glb.mesh('FlowingHair', vertices, weights, uv, faces, material, flowing=True)


def fitted_hair(avatar, glb, style, name):
    """Build one opaque, continuous surface with a fitted hairline and a connected style."""
    if style == 'bald':
        return
    fitting = np.frombuffer(sha256((name + '-hair').encode()).digest()[:3], dtype=np.uint8) / 127.5 - 1
    sides, rows = 80, 24
    center = avatar.head('head') + np.array([0, avatar.height * .045, 0])
    azimuth = np.arange(sides) * math.tau / sides
    signed_angle = np.arctan2(np.sin(azimuth), np.cos(azimuth))
    angle = np.abs(signed_angle)
    front = np.maximum(0, np.cos(azimuth))
    back = np.maximum(0, -np.cos(azimuth))
    # A curved notch over each ear stays above the helix. Hair behind the notch can
    # fall down the nape or continue into a longer cut without entering the ear.
    ear = np.exp(-((angle - 1.61) / .25) ** 2)
    temple = np.exp(-((angle - .78) / .42) ** 2)
    part = .25 + fitting[1] * .16
    sweep = np.sin(signed_angle - part)
    strand_edges = (.75 + .55 * front) * np.sin(13 * azimuth + fitting[0]) + .46 * np.cos(23 * azimuth)
    if style == 'receding':
        outline = 92 - (33 + 4 * fitting[2]) * front - 8 * temple - 10 * ear + 25 * back
    elif style in ('short01', 'short02', 'short04'):
        outline = 91 - (34 if style == 'short04' else 31) * front - 10 * ear + 24 * back
        outline += (5 if style == 'short01' else 2) * sweep * front
    elif style in ('ponytail01', 'braid01'):
        outline = 93 - 31 * front - 9 * ear + 22 * back
        outline += (4 if style == 'ponytail01' else 7) * sweep * front
    else:
        if style == 'long01':
            outline = 88 - 33 * front - 11 * ear + 16 * back + 8 * sweep * front
        else:
            outline = 91 - 35 * front - 14 * ear + 16 * back + 9 * sweep * front
    if style == 'bob01' and name != 'laura':
        outline -= 8 * np.exp(-((angle - 1.29) / .27) ** 2)
    if name == 'laura':
        # Taper the small points in front of the ears into the side-swept fringe.
        outline -= 12 * np.exp(-((angle - 1.29) / .27) ** 2)
        strand_edges *= 1 - .78 * np.exp(-((angle - 1.29) / .33) ** 2)
    if name == 'marco':
        # A soft M at the forehead with more coverage at the nape.
        outline = 92 - 31 * front - 8 * temple - 10 * ear + 25 * back
        strand_edges *= .58
    if name == 'hazel':
        # A low, swept-back silhouette with a continuous nape behind each ear.
        outline = 93 - 31 * front - 8 * ear + 22 * back
        outline += 4 * sweep * front
        strand_edges *= .48
    outline += strand_edges
    fractions = np.arange(1, rows + 1)[:, None] / rows
    polar = np.radians(outline)[None, :] * fractions
    rays = np.array([np.sin(polar) * np.sin(azimuth), np.cos(polar), np.sin(polar) * np.cos(azimuth)])
    rays = np.vstack([[0, 1, 0], rays.reshape(3, -1).T])
    depths = fit_scalp(avatar, center, rays)
    length = fractions.repeat(sides, axis=1).flatten()
    volume = {'receding': .0020, 'short04': .0045, 'short01': .010, 'short02': .007,
              'ponytail01': .0045, 'braid01': .0065, 'bob01': .011, 'long01': .009}[style]
    crown = np.exp(-((length - .44) / .47) ** 2)
    flow = azimuth + .43 * np.sin(azimuth - part)
    comb = np.tile(1 + .23 * np.sin(flow * 3 + fitting[1]) + .09 * np.cos(flow * 9), rows)
    thickness = np.r_[.0012 + volume * .45, .0013 + volume * crown * comb * np.minimum(1, (1 - length) * 8)]
    cloud = tones = None
    if style != 'receding':
        samples, tones = artist_hair_samples(avatar, style)
        cloud = cKDTree(samples)
        # Keep the fitted hairline. Let visible original locks shape the volume
        # above it without carrying over gaps or floating card tips.
        vectors = samples - center
        radii = np.linalg.norm(vectors, axis=1)
        usable = (radii > .04) & (radii < .20)
        distances, nearby = cKDTree(vectors[usable] / radii[usable, None]).query(rays, k=12)
        outside = np.quantile(radii[usable][nearby], .67, axis=1)
        influence = np.r_[.35, np.clip((.92 - length) * 4, 0, .55)]
        reliable = (distances[:, -1] < .14) * influence
        artist_volume = np.clip(outside - depths, 0, .031)
        thickness += np.maximum(0, artist_volume - thickness) * reliable
    if style != 'receding' and name not in ('hazel', 'laura'):
        # Keep the fitted crown close without flattening the part or the ends.
        thickness[0] *= .70
        thickness[1:] = .0024 + (thickness[1:] - .0024) * (.56 + .22 * length)
    if name == 'laura':
        # Keep her bob low at the crown, with the nape covered and the ears exposed.
        thickness[0] = .003
        thickness[1:] = .0028 + (thickness[1:] - .0028) * (.28 + .30 * length)
    if style == 'receding':
        # Follow the scalp closely at the crown and taper the side and nape.
        thickness = np.r_[.0017, .0018 + .0011 * (1 - length) ** 2 * comb]
    if name == 'hazel':
        thickness[0] = .0027
        thickness[1:] = .0023 + (thickness[1:] - .0023) * .46
    shell = center + rays * (depths + thickness)[:, None]
    shell = shell[1:].reshape(rows, sides, 3)
    if style in ('ponytail01', 'braid01'):
        # Continue the swept hair to the nape and behind the ears. The localized
        # taper follows the head above the neck while leaving each ear visible.
        rim = np.clip((fractions - .67) / .33, 0, 1) ** 1.55
        rear = np.clip((angle - 1.67) / .78, 0, 1)
        rear = rear * rear * (3 - 2 * rear)
        shell[:, :, 1] -= rim * rear * .043
        shell[:, :, 2] -= rim * rear * .004
        # Follow the edge of the ear without concealing the helix.
        temple_edge = np.exp(-((angle - 1.29) / .31) ** 2)
        shell[:, :, 1] -= rim * temple_edge * .012
        shell[:, :, 0] += np.sign(signed_angle) * rim * temple_edge * .004
        behind_ear = np.exp(-((angle - 2.0) / .30) ** 2)
        shell[:, :, 0] += np.sign(signed_angle) * rim * behind_ear * .008

    if style in ('short01', 'short02', 'short04', 'receding'):
        hem = np.clip((fractions - .72) / .28, 0, 1) ** 2
        nape = np.clip((angle - 1.71) / .82, 0, 1)
        shell[:, :, 1] -= hem * nape * (.025 if style == 'receding' else .020)
        shell[:, :, 2] -= hem * nape * .004

    if style in ('bob01', 'long01'):
        # Build the longer back directly into the scalp surface. The sides clear
        # the outside of each ear before the lower section falls past it.
        skirt = np.clip((fractions - .58) / .42, 0, 1) ** 1.6
        drape = np.clip((angle - (1.08 if style == 'long01' else 1.32)) / (.90 if style == 'long01' else .72), 0, 1)
        drape = drape * drape * (3 - 2 * drape)
        length = (.095 if style == 'bob01' else .40) * (1 + .14 * fitting[2])
        locks = 1 + .055 * np.cos(flow * 7 + fitting[2]) + .025 * np.sin(flow * 15)
        shell[:, :, 1] -= skirt * drape * length * locks
        cheek = np.exp(-((angle - 1.53) / .35) ** 2)
        ear_side = np.exp(-((angle - 1.65) / .30) ** 2)
        shell[:, :, 0] += np.sign(np.sin(azimuth)) * (
            fractions ** 4 * (.027 if style == 'long01' else .010) * ear_side +
            skirt * (.018 * cheek + .045 * back * (1 - back)) * drape)
        if style == 'bob01':
            shell[:, :, 0] *= 1 - skirt * .10 * drape
        shell[:, :, 2] -= skirt * back * (.006 if style == 'bob01' else .052)
        shell[:, :, 2] += skirt * .008 * np.sin(fractions * 12 + flow * 5) * drape
    if style == 'bob01':
        nape = np.clip((angle - 1.55) / .90, 0, 1) ** 1.4
        hem = np.clip((fractions - .64) / .36, 0, 1) ** 2
        shell[:, :, 1] -= hem * nape * (.023 if name == 'laura' else .016)
        shell[:, :, 2] -= hem * nape * .009
    styled = np.vstack([center + rays[0] * (depths[0] + thickness[0]), shell.reshape(-1, 3)])
    vertices = list(styled)
    uvs = [(i / sides + .075 * math.sin(i * math.tau / sides - part) * (j / rows) ** .8,
            1 - j / rows) for j in range(rows + 1) for i in range(sides + 1)]
    faces = []
    tail = style in ('ponytail01', 'braid01')
    first, last, left, right = (12, 18, 35, 45) if style == 'ponytail01' else (17, 22, 35, 45)

    def index(row, side):
        return 1 + (row - 1) * sides + side % sides

    for row in range(rows):
        for side in range(sides):
            if tail and first <= row < last and left <= side < right:
                continue
            upper = row * (sides + 1) + side
            lower = upper + sides + 1
            a, b = (index(row, side), index(row, side + 1)) if row else (0, 0)
            c, d = index(row + 1, side), index(row + 1, side + 1)
            corners = [(a, upper), (c, lower), (d, lower + 1)]
            if row:
                corners.append((b, upper + 1))
            faces.append((corners, ''))

    if tail:
        # Use the same vertices along the edge of the scalp opening. Every
        # strand of the tail is part of the same mesh, including its base.
        bounds = ([(first, i) for i in range(left, right)] +
                  [(j, right) for j in range(first, last)] +
                  [(last, i) for i in range(right, left, -1)] +
                  [(j, left) for j in range(last, first, -1)])
        rim = [index(j, i) for j, i in bounds]
        rim_points = styled[rim]
        anchor = rim_points.mean(0)
        loop_angles = np.arctan2(rim_points[:, 1] - anchor[1], rim_points[:, 0] - anchor[0])
        previous = rim
        previous_uv = len(uvs)
        ring_size = len(rim)
        uvs.extend([(i / ring_size, 1) for i in range(ring_size + 1)])
        braid = style == 'braid01'
        steps = 26
        for step in range(1, steps + 1):
            ratio = step / steps
            radius = ((.025 if braid else .033) * (1 - ratio) ** .55 + .002)
            curl = np.sin(loop_angles * 3 + ratio * math.tau * 6) * (.19 if braid else .04)
            radius *= (1 + curl) * (1 - .41 * np.exp(-((ratio - .13) / .074) ** 2))
            # The root initially leaves the back of the head, then the tail
            # bends toward the shoulders. A small bias makes each cut distinct.
            drop = ratio ** (1.2 if braid else 1.52) * (.28 if braid else .32) * (1 + .16 * fitting[2])
            x = (.025 if braid else .017) * np.sin(ratio * 4.2) * fitting[0] + ratio * .026 * fitting[1]
            z = -.034 * (1 - np.exp(-ratio * 18)) - .032 * ratio
            if name == 'hazel':
                radius *= .86 + .12 * np.sin(ratio * math.pi)
                drop *= .83
                x += .023 * ratio ** 1.6
                z += .018 * ratio ** 2
            ring_center = anchor + [x, -drop, z]
            turn = min(1, ratio * 5)
            ring = ring_center + np.column_stack([np.cos(loop_angles) * radius,
                np.sin(loop_angles) * radius * (1 - turn), -np.sin(loop_angles) * radius * turn])
            current = list(range(len(vertices), len(vertices) + ring_size))
            vertices.extend(ring)
            current_uv = len(uvs)
            uvs.extend([(i / ring_size, 1 - ratio) for i in range(ring_size + 1)])
            for i in range(ring_size):
                n = (i + 1) % ring_size
                faces.append(([(previous[n], previous_uv + i + 1), (previous[i], previous_uv + i),
                               (current[i], current_uv + i), (current[n], current_uv + i + 1)], ''))
            previous, previous_uv = current, current_uv
        tip = len(vertices)
        vertices.append(ring_center + np.array([0, -.004, 0]))
        for i in range(ring_size):
            faces.append(([(previous[(i + 1) % ring_size], previous_uv + i + 1), (previous[i], previous_uv + i),
                           (tip, previous_uv + i)], ''))

    weights = np.zeros((len(vertices), len(avatar.names)))
    weights[:, avatar.ids['head']] = 1
    texture = receding_hair_texture() if style == 'receding' else 'scalp_strands.png'
    flowing = style in ('long01', 'ponytail01', 'braid01')
    mesh = 'FlowingHair' if flowing else 'Hair'
    positions = np.array(vertices)
    colors = shade_hair(positions, cloud, tones) if cloud is not None else None
    if name == 'laura':
        # Use her silver tint everywhere. Keep a little strand contrast and soften
        # the difference between the root and the rest of the same surface.
        colors[:, :3] = .61 + (colors[:, :3] - .61) * .43
    if colors is not None and name != 'laura':
        colors[:, :3] = .62 + (colors[:, :3] - .62) * .55
    if style == 'receding':
        # Soft salt-and-pepper variation in the same material across the scalp.
        swept = np.sin(azimuth * 11 + fractions * 13) * .045
        side = np.abs(np.sin(azimuth))
        shade = .85 + swept + .09 * side - .04 * fractions
        tone = np.r_[.86, shade.flatten()]
        colors = np.column_stack([tone, tone, tone, np.ones_like(tone)])
    thinning = style == 'receding'
    if thinning:
        uvs = [(i / sides, 1 - j / rows) for j in range(rows + 1) for i in range(sides + 1)]
    material = glb.material(mesh, texture, alpha=thinning)
    if thinning:
        glb.doc['materials'][material]['alphaCutoff'] = .50
    glb.mesh(mesh, positions, weights, np.array(uvs), faces, material, flowing=flowing, colors=colors)


def separates(avatar, glb, outfit, name, shirt, pants):
    denim = outfit == 'denim_shorts'
    cropped = outfit == 'active_crop'
    top, tw, tu, tf = garment_piece(avatar, 'female_sportsuit01' if cropped else 'female_casualsuit01', True)
    bottoms, bw, bu, bf = garment_piece(avatar, 'female_casualsuit01' if denim else 'female_sportsuit01', False)
    decoration = []
    if denim:
        # Trim the jean legs to the cut line and tint the folded cuffs separately.
        cutoff = -.24 + sha256(name.encode()).digest()[0] / 4200
        bf = split_cloth(bf, bottoms, cutoff, 1, True)
        decoration = split_cloth(bf, bottoms, cutoff + .070, 1, False)
        trim = '87a1b7'
    else:
        # Shorten the sleeves to broad straps and give the pants a jogger taper.
        x, y, z = top.T.copy()
        sleeve = np.clip((np.abs(x) - .151) / .105, 0, 1)
        top[:, 0] -= np.sign(x) * sleeve * .088
        top[:, 1] += sleeve * .036
        top[:, 1] -= np.exp(-(x / .085) ** 4) * np.clip((y - .40) / .14, 0, 1) * np.clip(z / .08, 0, 1) * .086
        fit_neckline(avatar, top, (np.abs(x) < .145) & (y > .395) & (z > .017))
        taper = np.clip((-bottoms[:, 1] - .18) / .54, 0, 1)
        centers = np.sign(bottoms[:, 0]) * .118
        bottoms[:, 0] -= (bottoms[:, 0] - centers) * taper * .16
        for face, group in bf:
            points = bottoms[[i for i, _ in face]]
            if abs(points[:, 0].mean()) > .145 and abs(points[:, 2].mean() - .012) < .041 and points[:, 1].mean() < -.06:
                decoration.append((face, group))
        trim = 'aaa89e'
    glb.mesh('WardrobeTop', top, tw, tu, tf, cloth_tint(glb, shirt), True, clearance=.004)
    detail = cloth_tint(glb, trim, .91)
    base = cloth_tint(glb, pants, .91)
    trim_faces = {id(face) for face, _ in decoration}
    labeled = [(face, 'trim' if id(face) in trim_faces else '') for face, _ in bf]
    glb.mesh('WardrobeBottoms', bottoms, bw, bu, labeled, base, True, clearance=.004,
             face_materials={'trim': detail})


class GLB:
    def __init__(self,avatar):
        self.avatar=avatar;self.data=bytearray()
        self.doc={"asset":{"version":"2.0","generator":"Booming Store avatar pipeline, adapted from Bartender Specialogist; CC0 graphics"},
            "scene":0,"scenes":[{"nodes":[0]}],"nodes":[{"name":"Avatar","children":[]}],
            "buffers":[{}],"bufferViews":[],"accessors":[],"meshes":[],"materials":[],"textures":[],"images":[],"skins":[]}
        for i,name in enumerate(avatar.names):
            parent=avatar.rig["bones"][name]["parent"]
            position=avatar.joints[i]-(avatar.joints[avatar.ids[parent]] if parent else 0)
            self.doc["nodes"].append({"name":name.replace(".","_"),"translation":position.tolist(),"children":[]})
            self.doc["nodes"][avatar.ids[parent]+1 if parent else 0]["children"].append(i+1)
        matrices=np.repeat(np.eye(4)[None],len(avatar.names),axis=0)
        matrices[:,:3,3]=-avatar.joints
        accessor=self.array(matrices.transpose(0,2,1).reshape(-1,16),"MAT4")
        self.doc["skins"].append({"name":"PatronRig","joints":list(range(1,len(avatar.names)+1)),"skeleton":avatar.ids["root"]+1,"inverseBindMatrices":accessor})

    def array(self,values,kind,component=5126,target=None,bounds=False):
        dtype={5126:"<f4",5125:"<u4",5123:"<u2"}[component]
        values=np.asarray(values,dtype=dtype)
        while len(self.data)%4:self.data.append(0)
        view={"buffer":0,"byteOffset":len(self.data),"byteLength":values.nbytes}
        if target:view["target"]=target
        self.doc["bufferViews"].append(view);self.data+=values.tobytes()
        accessor={"bufferView":len(self.doc["bufferViews"])-1,"componentType":component,"count":len(values),"type":kind}
        if bounds:accessor.update(min=values.min(0).tolist(),max=values.max(0).tolist())
        self.doc["accessors"].append(accessor)
        return len(self.doc["accessors"])-1

    def texture(self,path):
        self.doc["images"].append({"uri":"../"+path})
        self.doc["textures"].append({"source":len(self.doc["images"])-1})
        return {"index":len(self.doc["textures"])-1}

    def material(self,name,albedo,normal=None,ao=None,alpha=False,color=None):
        pbr={"metallicFactor":0,"roughnessFactor":.6 if name=="Skin" else .85}
        if albedo:pbr["baseColorTexture"]=self.texture(albedo)
        if color:pbr["baseColorFactor"]=color
        material={"name":name,"pbrMetallicRoughness":pbr,"doubleSided":alpha or name=="Clothing" or name.startswith("Uniform")}
        if normal:material["normalTexture"]=dict(self.texture(normal),scale=.7)
        if ao:material["occlusionTexture"]=dict(self.texture(ao),strength=.7)
        if alpha:material.update(alphaMode="MASK",alphaCutoff=.4)
        self.doc["materials"].append(material)
        return len(self.doc["materials"])-1

    def mesh(self,name,vertices,weights,uvs,faces,material,smooth=False,eye=False,flowing=False,clearance=0,face_materials=None,colors=None):
        vertices,weights=self.avatar.pose(vertices,weights)
        if smooth:
            values,uvs,faces=subdivide(np.hstack([vertices,weights]),uvs,faces)
            vertices,weights=values[:,:3],values[:,3:]
        triangles=[]
        for f,group in faces:
            for j in range(1,len(f)-1):triangles.append(([f[0],f[j],f[j+1]],group))
        if not triangles:return
        norms=np.zeros_like(vertices)
        for triangle,_ in triangles:
            ids=[p[0] for p in triangle]
            a,b,c=vertices[ids]
            n=np.cross(b-a,c-a)
            for i in ids:norms[i]+=n
        norms/=np.maximum(np.linalg.norm(norms,axis=1,keepdims=True),1e-10)
        vertices += norms * clearance
        mapping={};positions=[];normals=[];coords=[];influences=[];palette=[];indices=defaultdict(list)
        for triangle,group in triangles:
            for i,t in triangle:
                uv = uvs[t]
                # Subdivision can give a shared edge several UV indices with identical coordinates.
                key = (i, round(float(uv[0]), 7), round(float(uv[1]), 7))
                if key not in mapping:
                    mapping[key]=len(positions)
                    positions.append(vertices[i]);normals.append(norms[i]);coords.append([uv[0],1-uv[1]])
                    w=weights[i].copy()
                    if eye:
                        w[:]=0;w[self.avatar.ids['eye.L' if vertices[i][0]>0 else 'eye.R']]=1
                    influences.append(w)
                    if colors is not None:
                        palette.append(colors[i])
                surface = face_materials.get(group, material) if face_materials else material
                indices[surface].append(mapping[key])
        weights=np.maximum(np.array(influences),0)
        joints=np.argsort(weights,axis=1)[:,-8:][:,::-1]
        weights=np.take_along_axis(weights,joints,axis=1)
        weights/=np.maximum(weights.sum(1,keepdims=True),1e-10)
        attributes={"POSITION":self.array(positions,"VEC3",target=34962,bounds=True),
            "NORMAL":self.array(normals,"VEC3",target=34962),"TEXCOORD_0":self.array(coords,"VEC2",target=34962)}
        if colors is not None:
            attributes["COLOR_0"] = self.array(palette, "VEC4", target=34962)
        for layer in range(2):
            attributes[f"JOINTS_{layer}"]=self.array(joints[:,layer*4:layer*4+4],"VEC4",5123,34962)
            attributes[f"WEIGHTS_{layer}"]=self.array(weights[:,layer*4:layer*4+4],"VEC4",target=34962)
        primitives=[{"attributes":attributes,"indices":self.array(values,"SCALAR",5125,34963),"material":surface}
                    for surface,values in indices.items()]
        mesh={"name":name,"primitives":primitives}
        if flowing:
            primitive=primitives[0]
            points=np.array(positions);tip=np.clip((1.56-points[:,1])/.30,0,1)**1.5
            primitive["targets"]=[]
            for direction in [[.030,0,0],[-.030,0,0],[0,0,-.025]]:
                primitive["targets"].append({"POSITION":self.array(tip[:,None]*np.array(direction),"VEC3",bounds=True)})
            mesh.update(weights=[0,0,0],extras={"targetNames":["SwayLeft","SwayRight","SwayBack"]})
        self.doc["meshes"].append(mesh)
        self.doc["nodes"][0]["children"].append(len(self.doc["nodes"]))
        self.doc["nodes"].append({"name":name,"mesh":len(self.doc["meshes"])-1,"skin":0})

    def save(self,path):
        self.doc["buffers"][0]["byteLength"]=len(self.data)
        text=json.dumps(self.doc,separators=(",",":")).encode()
        text+=b" "*((-len(text))%4);self.data+=b"\0"*((-len(self.data))%4)
        with path.open("wb") as f:
            f.write(struct.pack("<4sII",b"glTF",2,12+8+len(text)+8+len(self.data)))
            f.write(struct.pack("<I4s",len(text),b"JSON"));f.write(text)
            f.write(struct.pack("<I4s",len(self.data),b"BIN\0"));f.write(self.data)
        print(path.name,len(self.data),"bytes",flush=True)


def prepare():
    OUTPUT.mkdir(parents=True,exist_ok=True)
    profiles=[
        ("gentleman_a","caucasian-male-young","male_casualsuit01","short02","middleage_lightskinned_male_diffuse.png"),
        ("gentleman_b","african-male-young","male_casualsuit01","short04","young_darkskinned_male_diffuse.png"),
        ("woman_a","caucasian-female-young","female_elegantsuit01","long01","young_lightskinned_female_diffuse.png"),
        ("woman_b","asian-female-young","female_elegantsuit01","bob01","young_lightskinned_female_diffuse3.png"),
        ("woman_c","african-female-young","female_elegantsuit01","braid01","young_darkskinned_female_diffuse.png")]
    for name,target,clothes,hair,skin in profiles:
        print("Preparing",name,flush=True)
        avatar=Avatar(target,name.startswith("woman"));glb=GLB(avatar)
        source_textures=[skin,hair+"_diffuse.png","eyebrow001.png","eyelashes01.png","brown_eye.png","teeth.png"]
        source_textures += [clothes+x for x in ["_diffuse.png","_normal.png","_ao.png"]]
        for texture in source_textures:
            destination=OUTPUT.parent/texture
            if not destination.exists() or not cmp(SOURCE/texture,destination,shallow=False):
                shutil.copyfile(SOURCE/texture,destination)
        skin_mat=glb.material("Skin",skin)
        glb.mesh("Skin",avatar.base,avatar.weights,np.array(avatar.uvs),avatar.skin_faces,skin_mat,True)
        cloth_mat=glb.material("Clothing",clothes+"_diffuse.png",clothes+"_normal.png",clothes+"_ao.png")
        glb.mesh("Clothing",*avatar.fitted(clothes),cloth_mat,True)
        for stem,texture in [(hair,hair+"_diffuse.png"),("eyebrow001","eyebrow001.png"),("eyelashes01","eyelashes01.png")]:
            glb.mesh(stem,*avatar.fitted(stem),glb.material("Hair" if stem==hair else stem,texture,alpha=True))
        glb.mesh("Eyes",*avatar.fitted("high-poly"),glb.material("Eyes","brown_eye.png"),eye=True)
        glb.mesh("Teeth",*avatar.fitted("teeth_base"),glb.material("Teeth","teeth.png"))
        glb.save(OUTPUT/(name+".glb"))



def garment_piece(avatar,stem,upper):
    vertices,weights,uvs,faces=avatar.fitted(stem)
    adjacent=defaultdict(set)
    for face,_ in faces:
        for i,_ in face:adjacent[i].update(j for j,_ in face)
    referenced = list(adjacent)
    seed = (max if upper else min)(referenced, key=lambda index: vertices[index, 1])
    selected={seed};pending=[seed]
    while pending:
        current=pending.pop()
        for other in adjacent[current]-selected:selected.add(other);pending.append(other)
    return vertices,weights,uvs,[(face,g) for face,g in faces if face[0][0] in selected]


def copy_texture(filename):
    destination = OUTPUT.parent / filename
    if not destination.exists() or not cmp(SOURCE / filename, destination, shallow=False):
        shutil.copyfile(SOURCE / filename, destination)
    return filename


def waist_edges(vertices, faces, upper):
    edges = {}
    for face, _ in faces:
        for first, second in zip(face, face[1:] + face[:1]):
            key = tuple(sorted([first[0], second[0]]))
            edges[key] = None if key in edges else (first, second)
    boundary = [edge for edge in edges.values() if edge is not None]
    start = (min if upper else max)(boundary, key=lambda edge: vertices[edge[0][0], 1])
    following = dict(boundary)
    return [start[0], *walk_edge(following, start[1], start[0])]


def walk_edge(following, current, start):
    while current[0] != start[0]:
        yield current
        # The boundary can cross an intentional texture seam.
        current = following[current] if current in following else next(
            value for corner, value in following.items() if corner[0] == current[0])


def sew_waist(top, top_edge, skirt, skirt_edge):
    # The blouse and skirt use different vertex counts. Advance around the two
    # waist rings together, joining each original boundary exactly once.
    center = np.array([0., .024])
    def ordered(vertices, edge, direction):
        index = max(range(len(edge)), key=lambda i: unit(vertices[edge[i][0], [0, 2]] - center)[1])
        return [edge[(index + i * direction) % len(edge)] for i in range(len(edge))]
    t = ordered(top, top_edge, 1)
    s = ordered(skirt, skirt_edge, -1)
    i = j = 0
    while i < len(t) or j < len(s):
        upper, lower = t[i % len(t)], s[j % len(s)]
        if (i + 1) * len(s) <= (j + 1) * len(t):
            face = [t[(i + 1) % len(t)], upper, lower]
            i += 1
        else:
            face = [upper, lower, s[(j + 1) % len(s)]]
            j += 1
        yield face, ''


def fit_neckline(avatar, top, fit):
    # Follow the chest after lowering the neckline so the fabric stays outside the skin.
    skin = [(face[0][0], j, k) for face, _ in avatar.skin_faces
            for (j, _), (k, _) in zip(face[1:-1], face[2:])]
    triangles = avatar.base[skin]
    triangles = triangles[np.all(triangles[:, :, 2] > -.034, axis=1)]
    a, b, c = triangles.transpose(1, 0, 2)
    ab, ac = b - a, c - a
    area = ab[:, 0] * ac[:, 1] - ab[:, 1] * ac[:, 0]
    valid = np.abs(area) > 1e-9
    area = np.where(valid, area, 1)
    for index in np.flatnonzero(fit):
        x, y, _ = top[index]
        u = ((x - a[:, 0]) * ac[:, 1] - (y - a[:, 1]) * ac[:, 0]) / area
        v = (ab[:, 0] * (y - a[:, 1]) - ab[:, 1] * (x - a[:, 0])) / area
        hits = valid & (u >= -1e-6) & (v >= -1e-6) & (u + v <= 1 + 1e-6)
        if hits.any():
            top[index, 2] = max(top[index, 2], (a[:, 2] + u * ab[:, 2] + v * ac[:, 2])[hits].max() + .014)


def dress(avatar, glb, hem_flare=.25, fabric=(.70, .73, .70, 1), neckline=0, length=0):
    top, top_weights, top_uv, top_faces = garment_piece(avatar, 'female_casualsuit01', True)
    skirt, skirt_weights, skirt_uv, skirt_faces = garment_piece(avatar, 'female_elegantsuit01', False)
    top_edge = waist_edges(top, top_faces, True)
    skirt_edge = waist_edges(skirt, skirt_faces, False)
    # Drape a continuous neckline and short sleeves without cutting ragged holes in the mesh.
    x, y, z = top.T.copy()
    scoop = np.exp(-(x / .10) ** 4) * np.clip((y - .38) / .13, 0, 1) * np.clip((z + .004) / .060, 0, 1)
    top[:, 1] -= neckline * scoop
    sleeve = np.clip((np.abs(x) - .15) / .10, 0, 1)
    top[:, 0] -= np.sign(x) * sleeve * neckline * .62
    top[:, 1] += sleeve * neckline * .28
    fit_neckline(avatar, top, (np.abs(x) < .145) & (y > .395) & (z > .017))
    waist = np.clip((skirt[:, 1] + .05) / .165, 0, 1)
    skirt[:, 1] -= waist * .099
    flare = np.clip((1.02 - (skirt[:, 1] + OFFSET[1])) / .43, 0, 1)
    skirt[:, 0] *= 1 + flare * hem_flare
    skirt[:, 2] *= 1 + flare * hem_flare * .55
    skirt[:, 1] -= flare * (.025 + length)
    skirt_boundary = [(i + len(top), t + len(top_uv)) for i, t in skirt_edge]
    seam = list(sew_waist(top, top_edge, np.vstack([top, skirt]), skirt_boundary))
    faces = top_faces + [([(i + len(top), t + len(top_uv)) for i, t in face], group) for face, group in skirt_faces]
    cloth = glb.material('Clothing', None, color=list(fabric))
    glb.mesh('Clothing', np.vstack([top, skirt]), np.vstack([top_weights, skirt_weights]),
             np.vstack([top_uv, skirt_uv]), faces + seam, cloth, True, clearance=.003)


def dress_skin(avatar, neckline=.405, leg_hem=-.10):
    # Keep the exposed neck, arms and legs of a short-sleeved dress.
    visible = []
    for face, group in avatar.faces:
        if group != 'body':
            continue
        p = avatar.base[[i for i, _ in face]]
        head = np.all(p[:, 1] > neckline) and np.all(np.abs(p[:, 0]) < .118)
        arm = np.all(np.abs(p[:, 0]) > .175) and np.all(p[:, 1] > .02)
        legs = np.all(p[:, 1] < leg_hem)
        if head or arm or legs:
            visible.append((face, group))
    return visible


def uniform(avatar, glb, sex, wardrobe=None, badge=True):
    """Collared shirt and tailored trousers, with separate colors and a sewn-on pocket badge."""
    shirt = 'female_elegantsuit01' if sex == 'female' else 'male_elegantsuit01'
    pants = 'male_elegantsuit01'
    top, weights, uv, faces = garment_piece(avatar, shirt, True)
    shirt_weights = weights
    shirt_faces = faces
    # A tucked hem terminates inside the trousers and shares their hip weights.
    if sex == 'female':
        hem = np.clip((.18 - top[:, 1]) / .13, 0, 1)
        top[:, 0] *= 1 - hem * .14
        top[:, 2] = top[:, 2] * (1 - hem * .26) - hem * .006
        top[:, 1] -= hem * .026
    top_name, top_material = ('WardrobeTop', cloth_tint(glb, wardrobe[0])) if wardrobe else (
        'UniformShirt', glb.material('Uniform shirt', None))
    glb.mesh(top_name, top, weights, uv, faces, top_material, True, clearance=.003)
    legs, weights, uv, faces = garment_piece(avatar, pants, False)
    if sex == 'female':
        waistband = np.clip((legs[:, 1] - .015) / .115, 0, 1)
        legs[:, 0] *= 1 + waistband * .075
        legs[:, 2] *= 1 + waistband * .075
    bottom_name, bottom_material = ('WardrobeBottoms', cloth_tint(glb, wardrobe[1])) if wardrobe else (
        'UniformTrousers', glb.material('Uniform trousers', None))
    glb.mesh(bottom_name, legs, weights, uv, faces, bottom_material, True, clearance=.003)
    if wardrobe or not badge:
        return

    # Attach the badge to the actual shirt surface so its position follows each fit and the rig.
    badge = np.array([[-.108, .354], [-.075, .354], [-.075, .370], [-.108, .370]])
    positions, influences = [], []
    for point in badge:
        hits = []
        for face, _ in shirt_faces:
            ids = [vertex for vertex, _ in face]
            for i in range(1, len(ids) - 1):
                indices = [ids[0], ids[i], ids[i + 1]]
                points = top[indices]
                if np.any(point < points[:, :2].min(axis=0)) or np.any(point > points[:, :2].max(axis=0)):
                    continue
                a, b, c = points[:, :2]
                basis = np.column_stack([b - a, c - a])
                if abs(np.linalg.det(basis)) < 1e-9:
                    continue
                u, v = np.linalg.solve(basis, point - a)
                barycentric = np.array([1 - u - v, u, v])
                if np.min(barycentric) >= -1e-6:
                    hits.append((barycentric @ points[:, 2], barycentric @ shirt_weights[indices]))
        if not hits:
            return
        depth, blend = max(hits, key=lambda hit: hit[0])
        positions.append([*point, depth + .005])
        influences.append(blend)
    glb.mesh('UniformBadge', np.array(positions), np.array(influences), np.zeros((4, 2)),
             [([(i, i) for i in range(4)], '')], glb.material('Uniform badge', None))


def prepare_cast():
    OUTPUT.mkdir(parents=True, exist_ok=True)
    if not all((OUTPUT.parent / name).exists() for name in ('scalp_strands.png', 'scalp_crop.png')):
        scalp_texture()
    roster = json.loads((ROOT / 'Assets/Customer/cast-roster.json').read_text())
    selected = {name for arg in sys.argv if arg.startswith('--avatars=') for name in arg.removeprefix('--avatars=').split(',')}
    for profile in roster:
        name, ancestry, sex, age, build, height, outfit, hair, skin = (
            profile[key] for key in ('asset', 'ancestry', 'sex', 'age', 'build', 'height', 'outfit', 'hair', 'skinAtlas'))
        if '--uniform-only' in sys.argv and outfit != 'uniform':
            continue
        if '--missing-only' in sys.argv and (OUTPUT / (name + '.glb')).exists():
            continue
        if selected and name not in selected:
            continue
        print('Preparing', name, flush=True)
        base = 'asian' if ancestry == 'south_asian' else ancestry
        target = f'{base}-{sex}-young'
        blends = []
        if ancestry == 'south_asian':
            blends += [(target, -.42), (f'caucasian-{sex}-young', .26), (f'african-{sex}-young', .16)]
        if age in ('adult', 'senior'):
            amount = .33 if age == 'adult' else .74
            blends += [(target, -amount), (f'{base}-{sex}-old', amount)]
        if age == 'teen':
            blends += [(target, -.15), (f'caucasian-{sex}-child', .15)]
        if build != 'average':
            shape, strength = {'fuller': ('averagemuscle-maxweight', .61), 'lean': ('averagemuscle-minweight', .40),
                               'athletic': ('maxmuscle-averageweight', .49)}[build]
            prefix = f'universal-{sex}-young-'
            blends += [(prefix + 'averagemuscle-averageweight', -strength), (prefix + shape, strength)]
        separate = outfit in ('denim_shorts', 'track_tank', 'active_crop')
        covered_by = 'male_elegantsuit01' if outfit in ('uniform', 'layered') else None if outfit == 'dress' or separate else outfit
        avatar = Avatar(target, sex == 'female', blends, height, covered_by, identity=name)
        if name == 'laura':
            # Keep the collar and cuffs filled without rendering hidden skin
            # across the shoulder and sleeve fabric.
            avatar.skin_faces = [(face, group) for face, group in avatar.skin_faces
                if all(avatar.base[i, 1] > .420 or abs(avatar.base[i, 0]) > .405 for i, _ in face)]
        if outfit == 'dress' or separate:
            avatar.skin_faces = dress_skin(avatar, .48 if outfit == 'denim_shorts' else .405,
                                           -.15 if outfit in ('denim_shorts', 'dress') else -.69)
        if outfit == 'active_crop':
            avatar.skin_faces += [(face, group) for face, group in avatar.faces if group == 'body' and
                all(.041 < avatar.base[i, 1] < .32 and abs(avatar.base[i, 0]) < .20 for i, _ in face)]
        glb = GLB(avatar)
        if name == 'laura':
            skin = clean_temples(avatar, skin)
        else:
            skin = clean_scalp(avatar, skin, cast=name not in ('marco', 'hazel'))
        glb.mesh('Skin', avatar.base, avatar.weights, np.array(avatar.uvs), avatar.skin_faces,
                 glb.material('Skin', skin), True)
        if outfit == 'uniform':
            uniform(avatar, glb, sex, badge=name != 'laura')
        elif outfit == 'layered':
            uniform(avatar, glb, sex, (profile['clothes'], profile['bottomTint']))
        elif outfit == 'dress':
            shaping = sha256(name.encode()).digest()
            dress(avatar, glb, .14 + shaping[0] / 680, neckline=.024 + shaping[1] / 6100,
                  length=shaping[2] / 3200 - .025)
        elif separate:
            separates(avatar, glb, outfit, name, profile['clothes'], profile['bottomTint'])
        else:
            diffuse, normal, ao = [outfit + suffix for suffix in ('_diffuse.png', '_normal.png', '_ao.png')]
            material = glb.material('Clothing', copy_texture(diffuse),
                                    copy_texture(normal) if (SOURCE / normal).exists() else None,
                                    copy_texture(ao) if (SOURCE / ao).exists() else None)
            glb.mesh('Clothing', *avatar.fitted(outfit), material, True, clearance=.004)
        fitted_hair(avatar, glb, hair, name)
        for stem in ('eyebrow001', 'eyelashes01'):
            glb.mesh(stem, *avatar.fitted(stem), glb.material(stem, copy_texture(stem + '.png'), alpha=True))
        glb.mesh('Eyes', *avatar.fitted('high-poly'), glb.material('Eyes', copy_texture('brown_eye.png')), eye=True)
        glb.mesh('Teeth', *avatar.fitted('teeth_base'), glb.material('Teeth', copy_texture('teeth.png')))
        glb.save(OUTPUT / (name + '.glb'))


def detail_normals():
    """Generate original 4096px normal maps for pores and fine fabric weave."""
    size = 4096
    rng = np.random.default_rng(148)
    grid = np.arange(size, dtype=np.float32)
    for name in ('skin', 'fabric'):
        if name == 'skin':
            height = rng.normal(0, .12, (size, size)).astype(np.float32)
            height += np.roll(height, 1, axis=0) + np.roll(height, 1, axis=1)
            height *= .20
            for scale, weight in [(4, .046), (16, .027)]:
                grain = rng.uniform(-1, 1, (size // scale, size // scale)).astype(np.float32)
                height += np.repeat(np.repeat(grain, scale, axis=0), scale, axis=1) * weight
        else:
            ridge = np.sin(grid * np.pi / 3) * .16
            height = ridge[:, None] * np.cos(grid[None, :] * np.pi / 6) + ridge[None, :] * np.cos(grid[:, None] * np.pi / 6)
        dx = np.roll(height, 1, axis=1) - np.roll(height, -1, axis=1)
        dy = np.roll(height, 1, axis=0) - np.roll(height, -1, axis=0)
        inverse = 1 / np.sqrt(1 + dx * dx + dy * dy)
        rgb = np.array([(dx * inverse + 1) * 127.5, (dy * inverse + 1) * 127.5, (inverse + 1) * 127.5], dtype=np.uint8)
        pixels = rgb.transpose(1, 2, 0)
        write_rgb_png(OUTPUT.parent / (name + '_detail_normal.png'), pixels)


def shopkeeper():
    """Keep the original cashier's face; tailor a cotton dress and softly moving long hair."""
    OUTPUT.mkdir(parents=True,exist_ok=True)
    if not all((OUTPUT.parent / name).exists() for name in ('scalp_strands.png', 'scalp_crop.png')):
        scalp_texture()
    prefix = 'universal-female-young-'
    avatar=Avatar("caucasian-female-young", True, [(prefix + 'averagemuscle-averageweight', -.12),
                  (prefix + 'averagemuscle-minweight', .12)], 1.015)
    avatar.skin_faces = dress_skin(avatar)
    glb=GLB(avatar)
    glb.mesh("Skin",avatar.base,avatar.weights,np.array(avatar.uvs),avatar.skin_faces,glb.material("Skin","young_lightskinned_female_diffuse.png"),True)
    dress(avatar, glb, .46, (.73, .80, .68, 1), neckline=.048, length=.035)
    owner_hair(avatar, glb)
    for stem in ('eyebrow001', 'eyelashes01'):
        glb.mesh(stem, *avatar.fitted(stem), glb.material(stem, copy_texture(stem + '.png'), alpha=True))
    glb.mesh("Eyes",*avatar.fitted("high-poly"),glb.material("Eyes","brown_eye.png"),eye=True)
    glb.mesh("Teeth",*avatar.fitted("teeth_base"),glb.material("Teeth","teeth.png"))
    glb.save(OUTPUT/"shopkeeper.glb")


def expressions():
    lines=(SOURCE/"face-poseunits.bvh").read_text().splitlines()
    channels=[];offset=0;name=""
    for line in lines:
        w=line.split()
        if not w:continue
        if w[0] in ["ROOT","JOINT"]:name=w[1]
        elif w[0]=="CHANNELS":channels.append((name,offset,w[2:]));offset+=int(w[1])
    start=next(i for i,line in enumerate(lines) if line.startswith("Frame Time:"))+1
    frames=[list(map(float,line.split())) for line in lines[start:] if line.strip()]
    names=json.loads((SOURCE/"face-poseunits.json").read_text())["framemapping"]
    def quat(axis,angle):return np.r_[np.array(axis)*math.sin(angle/2),math.cos(angle/2)]
    def product(a,b):return np.r_[a[3]*b[:3]+b[3]*a[:3]+np.cross(a[:3],b[:3]),a[3]*b[3]-np.dot(a[:3],b[:3])]
    groups={"Smile":[("MouthLeftPullUp",1),("MouthRightPullUp",1),("LeftCheekUp",.3),("RightCheekUp",.3)],
        "BlinkL":[("LeftUpperLidClosed",1),("LeftLowerLidUp",.25)],
        "BlinkR":[("RightUpperLidClosed",1),("RightLowerLidUp",.25)],
        "BrowLift":[("LeftOuterBrowUp",.4),("RightOuterBrowUp",.4),("LeftInnerBrowUp",.2),("RightInnerBrowUp",.2)],
        "Concern":[("LeftInnerBrowUp",.45),("RightInnerBrowUp",.45),("MouthLeftPullDown",.45),("MouthRightPullDown",.45)],
        "Talk":[("JawDrop",1)],"Pucker":[("LipsKiss",1)]}
    result={}
    for group,units in groups.items():
        angles=defaultdict(lambda:np.zeros(3));totals=defaultdict(float)
        for unit_name,weight in units:
            frame_data=frames[names.index(unit_name)]
            for bone,start,axes in channels:
                euler=np.array([frame_data[start+axes.index(axis+"rotation")] for axis in "XYZ"])
                if np.linalg.norm(euler)<.0001:continue
                angles[bone]+=euler*weight;totals[bone]+=weight
        result[group]={}
        for bone,euler in angles.items():
            x,y,z=np.radians(euler/max(1,totals[bone]))
            # The CC0 BVH uses Z-up coordinates; the game/glTF uses Y-up.
            q=product(product(quat([1,0,0],x),quat([0,0,1],-y)),quat([0,1,0],z))
            result[group][bone.replace(".","_")]=q.tolist()
    (OUTPUT.parent/"expression-poses.json").write_text(json.dumps(result,indent=2)+'\n')
    print("Prepared CC0 facial pose units for smiles, blinking, speaking and sipping.",flush=True)


if __name__=="__main__":
    if "--hair-textures" in sys.argv:
        scalp_texture()
    elif "--uniform-only" in sys.argv or "--missing-only" in sys.argv or "--models-only" in sys.argv:
        prepare_cast()
    elif "--cast-only" in sys.argv:
        expressions()
        detail_normals()
        prepare_cast()
    elif "--shopkeeper-only" in sys.argv:
        shopkeeper()
    else:
        expressions()
        prepare()
        detail_normals()
        prepare_cast()
        shopkeeper()
