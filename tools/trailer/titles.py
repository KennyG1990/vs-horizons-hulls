"""The words of the trailer as pictures with a clear ground, 1920 by 1080, in the game's own typefaces."""
import os; from PIL import Image, ImageDraw, ImageFont, ImageFilter
A = os.path.expandvars(r"%APPDATA%/Vintagestory/assets/game/fonts/"); OUT = "run/film/titles/"
F = {"bold": next((A + f for f in ("Montserrat-ExtraBold.ttf", "Montserrat-Bold.ttf") if os.path.exists(A + f)), "C:/Windows/Fonts/ariblk.ttf"), "name": next((A + f for f in ("Lora-Bold.ttf", "Almendra-Bold.otf", "Lora-Regular.ttf") if os.path.exists(A + f)), "C:/Windows/Fonts/georgiab.ttf")}
def card(name, lines, y=.80, face="bold", size=62, color=(255, 246, 224), space=4, gap=1.22, gold=None):
    im = Image.new("RGBA", (1920, 1080), (0, 0, 0, 0)); ink = Image.new("RGBA", im.size, (0, 0, 0, 0)); d = ImageDraw.Draw(ink); rows = [(l, size) if isinstance(l, str) else l for l in lines]; high = sum(s * gap for _, s in rows); at = 1080 * y - high / 2
    for k, (text, s) in enumerate(rows):
        f = ImageFont.truetype(F[face], int(s)); sp = space * s / 62; w = sum(d.textlength(c, f) + sp for c in text) - sp; x = 960 - w / 2
        for c in text: d.text((x, at), c, font=f, fill=(*((gold if gold and k == 0 else color)), 255)); x += d.textlength(c, f) + sp
        at += s * gap
    dark = Image.new("RGBA", im.size, (0, 0, 0, 0)); dark.putalpha(ink.getchannel("A").filter(ImageFilter.GaussianBlur(16)).point(lambda v: min(255, int(v * 1.9)))); near = Image.new("RGBA", im.size, (0, 0, 0, 0)); near.putalpha(ink.getchannel("A").filter(ImageFilter.GaussianBlur(3)).point(lambda v: min(200, int(v * 1.2))))
    im = Image.alpha_composite(Image.alpha_composite(Image.alpha_composite(im, dark), near), ink); im.save(OUT + name + ".png")
G = (255, 196, 92)
TITLES = [  # name, words, from, seconds
 ("t01", dict(lines=["In every building game,", "the house stays where you put it."], face="name", size=54, space=1), .8, 3.6), ("t02", dict(lines=["NOT ANYMORE."], size=92, y=.5, space=14), 7.3, 2.1),
 ("t03", dict(lines=["VINTAGE STORY", ("WITH REAL PHYSICS", 58)], size=96, space=10, gold=G, y=.79), 10.2, 3.0), ("t04", dict(lines=["WOOD FLOATS. IRON SINKS."]), 13.7, 2.6), ("t05", dict(lines=["HOT AIR RISES."]), 16.6, 2.2),
 ("t06", dict(lines=["EVERY BLOCK WEIGHS WHAT IT REALLY WEIGHS."], size=50, y=.945), 19.1, 2.8), ("t07", dict(lines=["BUILD A HULL. SEW A BALLOON. LIGHT THE BURNERS."], size=48, y=.86), 22.0, 3.8),
 ("t08", dict(lines=["ROPES THAT STRETCH. ROPES THAT SWING."], size=54), 26.3, 4.0), ("t09", dict(lines=["ROPES THAT SNAP."], size=70), 32.05, 1.8),
 ("t10", dict(lines=["ONE WINDMILL. THREE WINCHES. ZERO MAGIC."], size=52), 34.2, 4.0), ("t11", dict(lines=["DRAWBRIDGES THAT DROP."], size=62), 40.7, 1.3),
 ("t12", dict(lines=["THIS IS YOUR NEW BASE."], size=66), 42.4, 3.2), ("t13", dict(lines=["WALK THE DECK. BRING THE CREW."], size=58), 46.3, 3.4),
 ("t14", dict(lines=["REAL INSTRUMENTS."], size=60, y=.12), 50.2, 2.6), ("t15", dict(lines=["A WHOLE FLIGHT COURSE, INSIDE THE GAME."], size=50, y=.945), 53.05, 2.9),
 ("t16", dict(lines=["WE DIDN'T BUILD YOU AN AIRSHIP."], size=56), 56.1, 1.9), ("t17", dict(lines=["WE BUILT THE PHYSICS.", ("YOU BUILD EVERYTHING ELSE.", 56)], size=76, gold=G), 58.2, 3.7),
 ("t18", dict(lines=["NO STRINGS ATTACHED."], size=66), 62.6, 3.2), ("t19", dict(lines=["OKAY. SOME STRINGS."], size=66), 66.3, 2.1),
 ("t20", dict(lines=["HORIZONS & HULLS"], face="name", size=104, space=6, y=.80), 68.7, 1.75), ("t21", dict(lines=["REAL ROPES"], face="name", size=104, space=6, y=.80), 70.5, 1.7), ("t22", dict(lines=["ATLAS CORE"], face="name", size=104, space=6, y=.80), 72.25, 1.7),
 ("t23", dict(lines=[("BUILD THE SKY", 150), ("Mods for Vintage Story. In development.", 40)], face="name", size=150, space=10, gold=G, y=.76, gap=1.3), 74.1, 5.6)]
if __name__ == "__main__":
    print(F)
    for n, k, _, _ in TITLES: card(n, **k)
    print(len(TITLES))
