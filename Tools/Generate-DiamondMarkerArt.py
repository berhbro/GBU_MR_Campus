"""Rebuild original, code-native marker artwork. Requires Pillow; no network calls."""
from pathlib import Path
import math
import uuid
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parents[1]
ART = ROOT / 'Assets/GBU_MR/Art/DiamondMarker'
SOURCE = ROOT / 'ArtSource/DiamondMarker'
PREVIEW = ROOT / 'output/diamond-marker'
SIZE = (512, 768)
S = 4
POINTS = [(256, 80), (440, 264), (256, 448), (72, 264), (256, 80)]


def guid_meta(path, contents):
    meta = Path(str(path) + '.meta')
    if not meta.exists():
        meta.write_text('fileFormatVersion: 2\nguid: ' + uuid.uuid4().hex + '\n' + contents, encoding='utf-8')


def draw_icon(name, color, width, stem=False, halo=False):
    image = Image.new('RGBA', (SIZE[0] * S, SIZE[1] * S))
    points = [(x*S, y*S) for x, y in ([(256, 468), (256, 640)] if stem else POINTS)]
    if halo:
        glow = Image.new('RGBA', image.size)
        ImageDraw.Draw(glow).line(points, fill=color[:3] + (45,), width=width*S*2, joint='curve')
        image.alpha_composite(glow.filter(ImageFilter.GaussianBlur(5*S)))
    draw = ImageDraw.Draw(image)
    draw.line(points, fill=color, width=width*S, joint='curve')
    radius = width*S/2
    for x, y in points:
        draw.ellipse((x-radius, y-radius, x+radius, y+radius), fill=color)
    image = image.resize(SIZE, Image.Resampling.LANCZOS)
    # Bleed stroke RGB into transparent texels to avoid dark fringes with bilinear sampling.
    solid = Image.new('RGBA', SIZE, color[:3]+(0,))
    solid.putalpha(image.getchannel('A'))
    path = ART / (name + '.png')
    solid.save(path)
    path_data = 'M256 468 L256 640' if stem else 'M256 80 L440 264 L256 448 L72 264 Z'
    hex_color = '#%02x%02x%02x' % color[:3]
    (SOURCE / (name + '.svg')).write_text(
        f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 768" width="512" height="768">\n'
        f'  <path d="{path_data}" fill="none" stroke="{hex_color}" stroke-width="{width}" '
        'stroke-linecap="round" stroke-linejoin="round"/>\n</svg>\n', encoding='utf-8')
    return solid


def font(size):
    return ImageFont.truetype('C:/Windows/Fonts/msyh.ttc', size)


def preview(icons):
    board = Image.new('RGB', (1500, 880), '#101d2a')
    d = ImageDraw.Draw(board)
    d.text((70, 42), '空心菱形 · Unity 美术资源', font=font(38), fill='#edf7ff')
    d.text((70, 106), '透明中心 / 独立引导线 / 指向高亮 / 图标轻微浮动', font=font(22), fill='#9eb1c4')
    for index, (name, key) in enumerate([('常态', 'normal'), ('射线指向', 'hover'), ('可着色遮罩', 'mask')]):
        x = 280 + index*470
        d.rounded_rectangle((x-180, 200, x+180, 680), 22, fill='#172b3a', outline='#294356', width=2)
        icon = icons[key].resize((256,384), Image.Resampling.LANCZOS)
        stem = icons['stem'].resize((256,384), Image.Resampling.LANCZOS)
        board.paste(stem, (x-128, 242), stem)
        board.paste(icon, (x-128, 242), icon)
        d.text((x-70, 620), name, font=font(25), fill='#edf7ff')
    d.text((70, 737), '建议菱形宽 4 cm；点击区域单独设置，保持固定。', font=font(25), fill='#e3edf7')
    d.text((70, 789), '动画建议：上下 ±3 mm / 周期 2 s；名称与引导线不跳动。', font=font(24), fill='#9eb1c4')
    board.save(PREVIEW / 'diamond-marker-preview.png')
    frames = []
    for frame in range(48):
        canvas = Image.new('RGB', (600, 600), '#101d2a')
        y = round(math.sin(frame/48 * math.tau) * 14)
        d = ImageDraw.Draw(canvas)
        d.text((45, 24), '轻微浮动 · 动画示意', font=font(28), fill='#edf7ff')
        icon = icons['normal'].resize((300,450), Image.Resampling.LANCZOS)
        stem = icons['stem'].resize((300,450), Image.Resampling.LANCZOS)
        canvas.paste(stem, (150,100), stem)
        canvas.paste(icon, (150,100+y), icon)
        d.text((92, 544), '图标浮动，名称和点击区域固定', font=font(23), fill='#9eb1c4')
        frames.append(canvas)
    frames[0].save(PREVIEW/'diamond-marker-bob.gif', save_all=True, append_images=frames[1:], duration=42, loop=0, disposal=2)


def main():
    for folder in (ART, SOURCE, PREVIEW):
        folder.mkdir(parents=True, exist_ok=True)
    icons = {
        'normal': draw_icon('Diamond_Normal', (58, 211, 229, 255), 16),
        'hover': draw_icon('Diamond_Hover', (129, 244, 255, 255), 22, halo=True),
        'mask': draw_icon('Diamond_Mask', (255, 255, 255, 255), 16),
        'stem': draw_icon('Diamond_Stem', (58, 211, 229, 255), 8, stem=True),
    }
    for path in ART.glob('*.png'):
        guid_meta(path, '''TextureImporter:
  externalObjects: {}
  serializedVersion: 12
  mipmaps:
    enableMipMap: 0
    sRGBTexture: 1
  isReadable: 0
  textureSettings:
    serializedVersion: 2
    filterMode: 1
    aniso: 1
    mipBias: 0
    wrapU: 1
    wrapV: 1
    wrapW: 1
  nPOTScale: 0
  maxTextureSize: 1024
  textureCompression: 0
  compressionQuality: 100
  alphaUsage: 1
  alphaIsTransparency: 1
  textureType: 8
  textureShape: 1
  spriteMode: 1
  spriteMeshType: 0
  alignment: 9
  spritePivot: {x: 0.5, y: 0.65625}
  spritePixelsToUnits: 9200
  spriteExtrude: 1
  spriteBorder: {x: 0, y: 0, z: 0, w: 0}
  spriteSheet:
    serializedVersion: 2
    sprites: []
    outline: []
    physicsShape: []
    bones: []
    spriteID: 5e97eb03825dee720800000000000000
    internalID: 0
    vertices: []
    indices:
    edges: []
    weights: []
    secondaryTextures: []
    nameFileIdTable: {}
  spriteGenerateFallbackPhysicsShape: 0
  userData:
  assetBundleName:
  assetBundleVariant:
''')
    for folder in (ROOT/'Assets/GBU_MR/Art', ART):
        guid_meta(folder, 'folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n')
    preview(icons)
    print('Created transparent PNG sprites, editable SVG originals, static preview and animation preview.')


if __name__ == '__main__':
    main()
