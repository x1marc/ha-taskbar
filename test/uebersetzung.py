"""Nennt deutsche Texte, die in src/English.cs oder src/Ukrainian.cs fehlen. Start: py test/uebersetzung.py"""
import glob, os, re, sys

sys.stdout.reconfigure(encoding="utf-8")
os.chdir(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "src"))
TEXT = r'"((?:[^"\\]|\\.)*)"'
read = lambda f: open(f, encoding="utf-8-sig").read()
keys = lambda f: set(re.findall(r"\{ " + TEXT + r", ", read(f)))
used = set()
for f in sorted(glob.glob("*.cs")):
    t = read(f)
    found = re.findall(r"L\.T\(" + TEXT, t)
    found += re.findall(r'new\[\] ?\{ ?"\w*", ?' + TEXT, t)  # Auswahllisten: Schluessel, Beschriftung
    if f == "Devices.cs": found += re.findall(r'\{ "\w+", ' + TEXT + r" \}", t[t.index("Modes = new"):t.index("static string ModeName")])
    used |= {(f, x) for x in found if re.search(r"[A-Za-zÄÖÜäöü]{2}", x)}
for name, hint in (("English.cs", "gleich geschriebene Woerter brauchen keine"), ("Ukrainian.cs", "Namen wie Windows brauchen keine")):
    known = keys(name)
    missing = sorted((f, x) for f, x in used if x not in known)
    for f, x in missing: print(name, "|", f, "|", x)
    print(len(missing), "ohne Uebersetzung in", name, "(" + hint + ")")
both = keys("English.cs") - keys("Ukrainian.cs")
for x in sorted(both): print("Ukrainian.cs fehlt |", x)
