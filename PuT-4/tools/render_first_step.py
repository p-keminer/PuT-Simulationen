"""Build the First Step V2 from its component plan and board photographs in Blender."""
import json
from math import cos, pi, radians, sin
from pathlib import Path
import sys

import bpy
from bpy_extras.object_utils import world_to_camera_view
from mathutils import Vector

WIDTH, HEIGHT, TILT = 1120, 620, radians(22)
ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / "Workbench/Assets"
MODELS = ROOT / "Modelle"
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
anchors = {}


def material(name, code, roughness=.43, metal=0):
    rgb = [int(code[i:i+2], 16) / 255 for i in (0, 2, 4)]
    rgb = tuple(v / 12.92 if v <= .04045 else ((v + .055) / 1.055) ** 2.4 for v in rgb)
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    mat.diffuse_color = (*rgb, 1)
    shader = mat.node_tree.nodes["Principled BSDF"]
    shader.inputs["Base Color"].default_value = (*rgb, 1)
    shader.inputs["Roughness"].default_value = roughness
    shader.inputs["Metallic"].default_value = metal
    return mat


mat = material("Werkbank · Gummimatte", "304858", .92)
grid = material("Werkbank · Raster", "3B5564", .86)
pcb = material("PCB · Grüne Lötstoppmaske", "14654F", .48)
trace_mat = material("PCB · Leiterbahn unter Lötstopp", "477865", .55)
ink = material("PCB · Weißdruck", "CADCD0", .62)
plastic = material("Bauteil · Schwarzer Kunststoff", "171D22", .39)
epoxy = material("IC · Epoxidharz", "2C3137", .58)
steel = material("Kontakt · Vernickeltes Messing", "B3C0C4", .26, .8)
gold = material("Kontakt · Messing", "D2B171", .26, .72)
recess = material("Kontakt · Isolierung", "0D161A", .64)
ivory = material("Poti und BNC · Weißes Nylon", "E2E5DC", .43)
green = material("Mini-DIN und LEDs · Grün", "339B78", .27)
violet = material("Mini-DIN X6 · Violett", "7662AB", .35)
blue = material("Elko und Reset · Blau", "2E4C83", .32)
red = material("D5 und Sicherung · Rot", "942C3D", .33)
ceramic = material("Kondensator · Keramik", "C49342", .43)


def position(x, y, z):
    return Vector(((x - WIDTH / 2) / 100, (HEIGHT / 2 - y) / (100 * cos(TILT)), z))


def finish(name, surface, bevel):
    obj = bpy.context.object
    obj.name = name
    obj.data.materials.append(surface)
    if bevel:
        mod = obj.modifiers.new("Kantenradius", 'BEVEL')
        mod.width, mod.segments = bevel, 3
        obj.modifiers.new("Flächennormalen", 'WEIGHTED_NORMAL')
    return obj


def box(name, x, y, z, w, h, depth, surface, bevel=.013):
    bpy.ops.mesh.primitive_cube_add(size=1, location=position(x, y, z))
    bpy.context.object.dimensions = w / 100, h / (100 * cos(TILT)), depth
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    return finish(name, surface, bevel)


def cylinder(name, x, y, z, radius, depth, surface, axis="z", vertices=32, bevel=.007):
    angles = {"x": (0, pi/2, 0), "y": (pi/2, 0, 0), "z": (0, 0, 0)}
    bpy.ops.mesh.primitive_cylinder_add(vertices=vertices, radius=radius, depth=depth,
        location=position(x, y, z), rotation=angles[axis])
    return finish(name, surface, bevel)


def track(points, thickness=.010, surface=trace_mat):
    curve = bpy.data.curves.new("Leiterbahn", 'CURVE')
    curve.dimensions, curve.bevel_depth = '3D', thickness
    line = curve.splines.new('POLY')
    line.points.add(len(points)-1)
    for p, (x, y) in zip(line.points, points):
        p.co = (*position(x, y, .185), 1)
    obj = bpy.data.objects.new("Leiterbahn", curve)
    bpy.context.collection.objects.link(obj)
    curve.materials.append(surface)


def label(text, x, y, size=12, z=.192, surface=ink):
    bpy.ops.object.text_add(location=position(x, y, z))
    obj = bpy.context.object
    obj.name, obj.data.body = "Aufdruck · " + text, text
    obj.data.align_x, obj.data.align_y = 'CENTER', 'CENTER'
    obj.data.size = size / 100
    obj.data.materials.append(surface)


def mark(name, x, y, z):
    anchors[name] = position(x, y, z)


def screw(x, y, z):
    cylinder("Schlitzschraube", x, y, z, .095, .036, steel)
    slot = box("Schraubenschlitz", x, y, z + .021, 15, 2, .006, recess, .001)
    slot.rotation_euler.z = radians(25)


def header(name, x, y, n, rows=1):
    box(name + " · Sockel", x, y, .247, n*11+8, rows*13+6, .128, plastic)
    for row in range(rows):
        for i in range(n):
            xx, yy = x + 11*(i-(n-1)/2), y + 13*(row-(rows-1)/2)
            cylinder("Lötauge", xx, yy, .191, .040, .014, gold)
            box("Kontaktstift", xx, yy, .335, 3.6, 3.6, .125, gold, .003)
    mark(name, x, y, .40)


def dip(name, x, y, n, vertical=False):
    length = n*10 + 11
    box(name + " · DIP", x, y, .29, 33 if vertical else length, length if vertical else 33, .19, epoxy)
    for i in range(n):
        d = (i-(n-1)/2)*10
        for side in (-1, 1):
            xx, yy = (x+side*20, y+d) if vertical else (x+d, y+side*20)
            cylinder("DIP Lötauge", xx, yy, .20, .043, .02, gold)
            box("DIP Bein", xx, yy, .25, 8 if vertical else 4, 4 if vertical else 8, .076, steel, .003)
    label(name, x, y, 9, .39)


box("Antistatische Arbeitsmatte", 560, 310, -.24, 1230, 720, .38, mat, 0)
for x in range(20, WIDTH, 40):
    box("Mattenraster", x, 310, -.047, .55, 720, .002, grid, 0)
for y in range(20, HEIGHT, 40):
    box("Mattenraster", 560, y, -.046, 1230, .55, .002, grid, 0)

# PCB contour from the assembly diagram. The lower-right extension carries J10–J15.
outline = [(284, 53), (933, 53), (933, 577), (605, 577), (605, 483), (284, 483)]
vertices = [position(x, y, z) for z in (.07, .18) for x, y in outline]
faces = [(0, 1, 2, 3, 4, 5), (11, 10, 9, 8, 7, 6)]
faces += [(i, i+6, (i+1)%6+6, (i+1)%6) for i in range(6)]
mesh = bpy.data.meshes.new("First Step Leiterplattenkontur")
mesh.from_pydata(vertices, [], faces)
board = bpy.data.objects.new("PT First Step V2 · Leiterplatte", mesh)
bpy.context.collection.objects.link(board)
board.data.materials.append(pcb)
bevel = board.modifiers.new("Leiterplattenkante", 'BEVEL')
bevel.width, bevel.segments = .012, 2
for x, y in [(304, 70), (916, 70), (304, 410), (916, 410), (916, 558)]:
    cylinder("Schwarzer Distanzbolzen", x, y, .016, .102, .135, plastic, vertices=6)
    screw(x, y, .205)
for i in range(6):
    track([(617+i*10, 256), (632+i*10, 278), (667+i*8, 278), (690+i*7, 320), (690+i*7, 544)])
    track([(439+i*9, 249), (406+i*7, 284), (406+i*7, 390), (343+i*26, 449)])
    track([(630, 224+i*8), (663, 224+i*8), (697, 188+i*8), (876, 188+i*8)])

box("IC1 · PLCC-Fassung", 557, 267, .258, 171, 160, .143, plastic, .034)
box("IC1 · AT89C51CC03", 557, 267, .378, 122, 113, .135, epoxy, .028)
for i in range(11):
    d = (i-5)*10
    for side in (-1, 1):
        box("IC1 J-Kontakt", 557+d, 267+side*64, .345, 4, 12, .055, steel, .009)
        box("IC1 J-Kontakt", 557+side*70, 267+d, .345, 12, 4, .055, steel, .009)
label("ATMEL", 557, 252, 18, .447)
label("AT89C51CC03", 557, 271, 12, .447)
label("IC1  /  PLCC44", 557, 287, 8, .447)
cylinder("IC1 Pin-1-Markierung", 509, 223, .445, .033, .009, recess)
dip("MAX232", 754, 218, 8)
dip("74HCT04", 548, 372, 7)
dip("74HCT02", 716, 342, 7, vertical=True)
header("X4 LCD", 643, 159, 8, 2)
label("X4  LCD", 637, 179, 11)
box("Q1 Quarzgehäuse", 506, 164, .299, 59, 19, .154, steel, .055)
label("11.0592 MHz", 506, 164, 7, .377, recess)

# Coaxial X2, with a white insulating body, plated bayonet lugs and a recessed tip.
box("X2 weißer BNC Sockel", 319, 232, .391, 69, 78, .418, ivory, .035)
cylinder("X2 Sicherungsmutter", 285, 232, .445, .252, .116, steel, 'x', 6)
cylinder("X2 Bajonettkörper", 260, 232, .445, .200, .48, steel, 'x')
cylinder("X2 Innenisolator", 235, 232, .445, .157, .012, recess, 'x')
cylinder("X2 Innenkontakt", 233, 232, .445, .045, .023, gold, 'x')
for delta in (-1, 1):
    cylinder("X2 Bajonettstift", 252, 232+delta*20, .445, .032, .08, steel, 'y')
mark("PT X2 BNC", 234, 232, .47)
label("X2", 319, 287, 13)

for name, x, y, facing, color in [("X5", 319, 338, "x", green), ("X6", 502, 76, "y", violet), ("X7", 603, 76, "y", green)]:
    box(name + " Abschirmung", x, y, .41, 70, 65, .435, steel, .031)
    a, b = (x-36, y) if facing == "x" else (x, y-34)
    cylinder(name + " Einlass", a, b, .405, .229, .019, recess, facing)
    cylinder(name + " Einsatz", a-(facing == "x")*2, b-(facing == "y")*2, .405, .185, .014, color, facing)
    for index, (p, h) in enumerate([(-9,.07),(0,.10),(9,.07),(-9,-.05),(0,-.09),(9,-.05)]):
        px, py = (a-3, b+p) if facing == "x" else (a+p, b-3)
        cylinder(name + f" Kontaktöffnung {index+1}", px, py, .405+h, .021, .010, recess, facing)
    label(name, x, y+42, 11)
# The four modeled Mini-DIN nets use an accessible breakout next to X5 in the workbench.
for i, pin in enumerate((1, 3, 4, 5)):
    mark(f"PT X5.{pin}", 177, 313+i*39, .18)

box("X8 DE-9 Gehäuse", 912, 219, .399, 47, 128, .422, plastic, .029)
box("X8 Flansch", 939, 219, .405, 11, 134, .405, steel, .032)
box("X8 Steckerschirm", 952, 219, .414, 28, 91, .297, steel, .039)
box("X8 Isolierkörper", 968, 219, .416, 4, 77, .202, recess, .020)
for row, count in enumerate((5, 4)):
    for i in range(count):
        cylinder("X8 Pin", 973, 219+(i-(count-1)/2)*13, .37+row*.095, .021, .09, gold, 'x')
for delta in (-55, 55):
    cylinder("X8 Sechskant", 950, 219+delta, .41, .069, .19, steel, 'x', 6)
label("X8  RS-232", 868, 218, 11)
for i, pin in enumerate(("2 RXD", "3 TXD", "5 GND")):
    mark(f"PT X8.{pin}", 1020, 182+i*36, .20)

for i, (x, y) in enumerate(((398, 89), (330, 136)), start=10):
    axis = 'y' if i == 10 else 'x'
    cylinder(f"R{i} Poti", x, y, .38, .225, .20, plastic, axis)
    px, py = (x, y-22) if axis == 'y' else (x-22, y)
    cylinder(f"R{i} Nylonachse", px, py, .38, .089, .36, ivory, axis)
    for j in range(20):
        angle = 2*pi*j/20
        groove = cos(angle)*.085*100
        cylinder("Achsenrändel", px+(groove if axis=='y' else 0), py+(groove if axis=='x' else 0),
                 .38+sin(angle)*.085, .009, .34, ivory, axis, 12)
    mark(f"R{i}", x, y+25, .27)
    label(f"R{i}", x+24, y+17, 10)

for i, y in enumerate(range(555, 425, -22), start=10):
    header(f"J{i}", 761, y, 3)
header("J1", 443, 140, 2)
header("J2", 717, 115, 2)
mark("PT J1.1 AGND", 405, 137, .22)
for i in range(4):
    x = 333+i*80
    for px in (x-11, x+11):
        for py in (442, 462):
            cylinder("Taster Lötpad", px, py, .202, .052, .021, steel)
    box(f"T{i+1} Metallrahmen", x, 452, .259, 30, 29, .136, steel, .018)
    cylinder(f"T{i+1} Druckkappe", x, 452, .37, .091, .14, plastic, bevel=.019)
    mark(f"T{i+1}", x, 452, .448)
    label(f"T{i+1}", x, 476, 10)
    y = 558 - i * 34
    cylinder(f"D{i+1} Fassung", 642, y, .239, .088, .082, plastic)
    cylinder(f"D{i+1} Linse", 642, y, .33, .063, .133, green, bevel=.031)
    mark(f"D{i+1}", 642, y, .40)
    label(f"D{i+1}", 657, y, 9)
for x, y, name, color in [(694, 533, "T5", red), (694, 460, "T6", blue)]:
    box(name+" Metallrahmen", x, y, .256, 31, 33, .13, steel)
    cylinder(name+" Druckkappe", x, y, .35, .088, .132, color, bevel=.025)

cylinder("S1 Piezo", 433, 322, .343, .306, .313, plastic, bevel=.027)
cylinder("S1 Schallöffnung", 433, 322, .503, .060, .011, recess)
label("S1", 429, 363, 11)
for i, (x, y) in enumerate(((442, 406), (666, 260), (665, 295), (794, 270), (810, 155), (837, 302), (853, 371), (816, 456))):
    size = .086 if i in (0, 6, 7) else .067
    body = blue if i in (0, 6, 7) else plastic
    cylinder(f"C{i} Elektrolyt", x, y, .325, size, .29, body)
    cylinder(f"C{i} Aluminiumdeckel", x, y, .475, size*.85, .023, steel)
    box("Sollbruchprägung", x, y, .488, size*115, 1.2, .003, recess, 0)
for x, y in [(447, 211), (409, 268), (458, 367), (830, 427), (813, 497), (823, 523), (477, 131)]:
    cylinder("Keramikkondensator", x, y, .227, .056, .084, ceramic, bevel=.025)
for i in range(4):
    x, y = 391+i*18, 182
    cylinder("Widerstandsdraht", x, y, .208, .014, .32, steel, 'y')
    cylinder(f"R{i+3} Widerstand", x, y, .236, .044, .22, trace_mat, 'y')
    for d, band in [(-6, red), (0, recess), (6, gold)]:
        cylinder("Widerstandsring", x, y+d, .236, .045, .019, band, 'y')

for i, (x, y, pin) in enumerate([(782, 75, 1), (817, 75, 2), (782, 106, 3), (817, 106, 4)]):
    box(f"X3.{pin} Schraubklemme", x, y, .306, 31, 28, .25, plastic)
    screw(x, y, .441)
    mark({1:"PT X3.1 +5 V",2:"PT X3.2",3:"PT X3.3",4:"PT X3.4 GND"}[pin], x, y, .47)
label("X3", 842, 96, 11)
box("S2 Codierschalter", 877, 90, .342, 52, 55, .33, plastic, .023)
cylinder("S2 Wähler", 877, 90, .516, .158, .042, epoxy)
label("S2", 873, 92, 10, .539)
box("X1A Netzteilbuchse", 907, 346, .431, 58, 52, .5, plastic, .032)
cylinder("X1A Buchseneinsatz", 938, 346, .407, .145, .024, recess, 'x')
cylinder("X1A Mittelstift", 940, 346, .407, .034, .070, steel, 'x')
mark("Power", 979, 346, .25)
label("X1A", 859, 346, 10)
cylinder("F1 Sicherung", 821, 340, .38, .215, .36, red, bevel=.035)
label("F1", 821, 340, 14, .565)
box("IC5 Kühlkörper", 906, 492, .325, 45, 123, .29, plastic)
for i in range(5):
    box("IC5 Kühlrippe", 889+i*8, 492, .533, 3, 123, .17, epoxy)
box("X1B Schraubklemme", 842, 550, .318, 62, 43, .26, plastic)
for dx in (-16, 16):
    screw(842+dx, 550, .47)
cylinder("D5 Linse", 841, 485, .302, .088, .214, red, bevel=.033)
mark("D5", 841, 485, .411)


def light(name, power, coords, size):
    bpy.ops.object.light_add(type='AREA', location=coords)
    lamp = bpy.context.object
    lamp.name = name
    lamp.rotation_euler = (-lamp.location).to_track_quat('-Z', 'Y').to_euler()
    lamp.data.energy, lamp.data.size = power, size


light("Softbox links", 1150, (-4,-1,8), 7)
light("Frontal", 400, (4,-6,5), 5)
light("Streiflicht", 690, (4,4,6), 4)
bpy.ops.object.camera_add(location=(0, -24*sin(TILT), 24*cos(TILT)))
camera = bpy.context.object
camera.rotation_euler = (-camera.location).to_track_quat('-Z', 'Y').to_euler()
camera.data.type, camera.data.ortho_scale = 'ORTHO', WIDTH / 100
scene.camera = camera
scene.world = bpy.data.worlds.new("Studiolicht")
scene.world.use_nodes = True
scene.world.node_tree.nodes["Background"].inputs["Strength"].default_value = .31
scene.view_settings.view_transform = 'AgX'
scene.render.engine = 'CYCLES'
scene.cycles.samples, scene.cycles.use_denoising = 24, True
scene.render.resolution_x, scene.render.resolution_y = WIDTH*3//2, HEIGHT*3//2
scene.render.image_settings.file_format = 'PNG'
scene.render.image_settings.color_mode = 'RGB'
ASSETS.mkdir(parents=True, exist_ok=True)
MODELS.mkdir(parents=True, exist_ok=True)
bpy.context.view_layer.update()
coordinates = {}
for name, point in anchors.items():
    p = world_to_camera_view(scene, camera, point)
    coordinates[name] = [round(p.x * WIDTH, 2), round((1-p.y) * HEIGHT, 2)]
(ASSETS / "first-step-anschluesse.json").write_text(json.dumps(coordinates, indent=2), encoding="utf-8")
scene.render.filepath = str(ASSETS / "first-step.png")
if "--anchors-only" not in sys.argv:
    bpy.ops.render.render(write_still=True)
    bpy.ops.object.select_all(action='DESELECT')
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type == 'VIEW_3D':
                view = area.spaces.active.region_3d
                view.view_location = (.8, 0, 0)
                view.view_rotation = camera.rotation_euler.to_quaternion()
                view.view_distance = 9
                view.view_perspective = 'ORTHO'
                area.spaces.active.shading.color_type = 'MATERIAL'
    scene.render.filepath = "//first-step.png"
    bpy.ops.wm.save_as_mainfile(filepath=str(MODELS / "PT First Step V2.blend"), compress=True)
