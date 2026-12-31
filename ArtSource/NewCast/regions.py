"""What can be dyed on each new body: <Name>_Regions.png with hair in red, the top in green, legwear in blue and skin in alpha,
in the body's own UVs, and <Name>.json with the colours the game needs to dye them. Called by build.py.

A texel is sorted by its paint (hue, saturation, value of the base colour) and by where it sits on the body in the
T-pose, so the same red can be a cap up high and trousers lower down. The rules are per body, in RULES."""
import bpy, json
import numpy as np

SIZE = 2048


def positions(obj):
    """(SIZE, SIZE, 3) rest position of every texel and which texels are used, by baking an emission of the position."""
    sc = bpy.context.scene
    img = bpy.data.images.new('positions', SIZE, SIZE, alpha=False, float_buffer=True, is_data=True)
    mat = bpy.data.materials.new('positions'); mat.use_nodes = True
    nt = mat.node_tree
    for n in list(nt.nodes): nt.nodes.remove(n)
    out = nt.nodes.new('ShaderNodeOutputMaterial'); em = nt.nodes.new('ShaderNodeEmission')
    tc = nt.nodes.new('ShaderNodeTexCoord'); add = nt.nodes.new('ShaderNodeVectorMath')
    add.operation = 'ADD'; add.inputs[1].default_value = (4, 4, 4)
    nt.links.new(tc.outputs['Object'], add.inputs[0]); nt.links.new(add.outputs[0], em.inputs['Color'])
    nt.links.new(em.outputs[0], out.inputs['Surface'])
    tex = nt.nodes.new('ShaderNodeTexImage'); tex.image = img; nt.nodes.active = tex
    own = obj.data.materials[0]; obj.data.materials[0] = mat
    bpy.ops.object.select_all(action='DESELECT'); obj.select_set(True); bpy.context.view_layer.objects.active = obj
    sc.render.engine = 'CYCLES'; sc.cycles.samples = 1; sc.cycles.device = 'CPU'
    sc.render.bake.use_selected_to_active = False; sc.render.bake.margin = 0
    bpy.ops.object.bake(type='EMIT')
    obj.data.materials[0] = own
    a = np.empty(SIZE * SIZE * 4, dtype=np.float32); img.pixels.foreach_get(a); a = a.reshape(SIZE, SIZE, 4)
    bpy.data.images.remove(img); bpy.data.materials.remove(mat)
    return a[..., :3] - 4, a[..., 0] > .5


def hsv(a):
    mx, mn = a.max(-1), a.min(-1); d = mx - mn
    r, g, b = a[..., 0], a[..., 1], a[..., 2]
    safe = np.maximum(d, 1e-6)
    h = np.where(mx == r, ((g - b) / safe) % 6, np.where(mx == g, (b - r) / safe + 2, (r - g) / safe + 4))
    return np.where(d > 1e-6, h * 60, 0), np.where(mx > 1e-6, d / np.maximum(mx, 1e-6), 0), mx


def linear(c):
    c = np.asarray(c, dtype=np.float64)
    return np.where(c <= .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4)


def hue_in(h, a, b):
    return ((h - a) % 360) <= ((b - a) % 360)


# Each body: name -> rule(h, s, v, x, y, z) for hair, top, legs, skin. x is sideways from the middle, z the height in metres.
def jock(h, s, v, x, y, z):
    ax = np.abs(x)
    cap = hue_in(h, 340, 12) & (s > .55) & ((z > 1.655) | ((y > .03) & (z > 1.56)))
    # His stubble is a soft shadow on the jaw: as a hard-edged hair patch it turns into blotches, so it stays paint.
    jaw = (z < 1.57) & (ax < .125) & (y < .06)
    hair = hue_in(h, 30, 58) & (s > .3) & (v > .45) & (z > 1.42) & ~cap & ~jaw
    shirt = hue_in(h, 195, 255) & (v < .45) & (z > .82) & (z < 1.5)
    shorts = hue_in(h, 28, 60) & (s > .1) & (s < .5) & (v > .4) & (z > .5) & (z < .98) & (ax < .33)
    # Their ochre stains are the colour of his knees: below the belly and above the hem everything warm is cloth.
    shorts |= (z > .66) & (z < .9) & (ax < .33) & hue_in(h, 10, 60) & (s < .8) & ~shirt
    face = (z > 1.42) & (z < 1.66) & (y < .06) & (ax < .13)
    skin = (hue_in(h, 5, 38) & (s > .38) & (v > .45)) | (face & hue_in(h, 345, 5) & (s > .3) & (v > .45))   # the flush too
    return hair, shirt, shorts, skin & ~hair & ~shorts & ~cap


def curls(h, s, v, x, y, z):
    ax = np.abs(x)
    face = (ax < .085) & (y < 0) & (z > 1.28) & (z < 1.505)
    hair = hue_in(h, 0, 32) & (s > .55) & (v < .72) & (z > 1.2) & ~face
    jacket = hue_in(h, 165, 215) & (s > .2) & (z > .95) & (z < 1.45)
    trousers = hue_in(h, 350, 25) & (s > .5) & (z > .08) & (z < 1.02) & (ax < .3)
    skin = hue_in(h, 8, 40) & (s > .25) & (s < .62) & (v > .55) & ~trousers
    skin |= face & hue_in(h, 350, 40) & (s > .25) & (s < .8) & (v > .5)      # cheeks, nose and lips go with the skin
    skin |= (ax < .115) & (y < 0) & (z > 1.28) & (z < 1.45) & hue_in(h, 350, 40) & (s > .25) & (s < .8) & (v >= .72)   # the flush by her ears
    return hair, jacket, trousers, skin & ~hair


def varsity(h, s, v, x, y, z):
    ax = np.abs(x)
    jacket = hue_in(h, 30, 55) & (s > .45) & (v > .55) & (z > .8) & (z < 1.5) & (ax < .34)
    jeans = (s < .35) & (v < .36) & (z > .12) & (z < .98) & (ax < .3)
    eyes = (z > 1.562) & (z < 1.614) & (ax < .08) & (y < -.05)
    beard = (z > 1.42) & (ax < .105) & (y < .03)
    # Black is also the stripes of his collar, which wraps the neck behind and beside the beard.
    hair = (v < .22) & ((z > 1.57) | beard) & ~eyes
    skin = hue_in(h, 8, 40) & (s > .35) & (v > .2) & (v < .75) & ((z > 1.3) | (ax > .6)) & ~jacket
    return hair, jacket, jeans, skin & ~hair


RULES = {'Jock': jock, 'Curls': curls, 'Varsity': varsity}


def smooth(m, valid):
    """Drop specks and close pinholes: a 5x5 majority inside the used texels."""
    f = m.astype(np.float32); n = valid.astype(np.float32); f *= n
    acc = np.zeros_like(f); cnt = np.zeros_like(f)
    for dy in range(-2, 3):
        for dx in range(-2, 3):
            acc += np.roll(np.roll(f, dy, 0), dx, 1); cnt += np.roll(np.roll(n, dy, 0), dx, 1)
    return (acc > .5 * np.maximum(cnt, 1)) & valid


def bake(obj, image, name, path, log):
    pos, valid = positions(obj)
    n = image.size[0]
    assert n == SIZE, image.size[:]
    a = np.empty(n * n * 4, dtype=np.float32); image.pixels.foreach_get(a); rgb = a.reshape(n, n, 4)[..., :3]
    h, s, v = hsv(rgb)
    x, y, z = pos[..., 0], pos[..., 1], pos[..., 2]
    if '--stats' in __import__('sys').argv:
        key = (h // 30).astype(int) * 9 + ((s > .35).astype(int) + (s > .65)) * 3 + (v > .25).astype(int) + (v > .6)
        for k in np.unique(key[valid]):
            m = valid & (key == k); share = m.sum() / valid.sum()
            if share > .01:
                print(f'  hue {30 * (k // 9):3d}+ sat{(k % 9) // 3} val{k % 3} {share * 100:5.1f}%  z {np.percentile(z[m], 5):.2f}-{np.percentile(z[m], 95):.2f}'
                      f'  |x| {np.percentile(np.abs(x[m]), 50):.2f}  y {np.percentile(y[m], 50):+.2f}  rgb {np.round(rgb[m].mean(0), 2)}', file=log)
    masks = [smooth(m & valid, valid) for m in RULES[name](h, s, v, x, y, z)]
    out = np.zeros((n, n, 4), dtype=np.float32)
    for i, m in enumerate(masks): out[..., i] = m
    # Spread each island's value into the gutter so mip maps don't pull black in.
    filled = valid.copy()
    for _ in range(6):
        grow = np.zeros_like(out); cnt = np.zeros((n, n), dtype=np.float32)
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            src = np.roll(np.roll(filled, dy, 0), dx, 1)
            grow += np.roll(np.roll(out, dy, 0), dx, 1) * src[..., None]; cnt += src
        edge = ~filled & (cnt > 0)
        out[edge] = (grow[edge] / cnt[edge][:, None] > .5)
        filled |= edge
    img = bpy.data.images.new(name + '_Regions', n, n, alpha=True, is_data=True)
    img.pixels.foreach_set(out.ravel()); img.filepath_raw = path; img.file_format = 'PNG'; img.save()
    bpy.data.images.remove(img)
    lin = linear(rgb)
    luma = lin @ np.array([.27, .60, .13])
    info = {'skin': [round(float(c), 4) for c in lin[masks[3]].mean(0)]}
    for key, m in zip(('hair', 'top', 'legs'), masks):
        info[key + 'Luma'] = round(float(np.median(luma[m])), 4)
        info[key] = [round(float(c), 4) for c in lin[m].mean(0)]
    with open(path.replace('_Regions.png', '.json'), 'w') as f: json.dump(info, f, indent=1)
    print(name, 'regions', {k: f'{m.sum() / valid.sum() * 100:.1f}%' for k, m in zip(('hair', 'top', 'legs', 'skin'), masks)}, info, file=log)
