"""Nennt deutsche Texte, die in src/English.cs fehlen. Start: py test/uebersetzung.py"""
import glob, os, re, sys

sys.stdout.reconfigure(encoding="utf-8")
os.chdir(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "src"))
TEXT = r'"((?:[^"\\]|\\.)*)"'
read = lambda f: open(f, encoding="utf-8-sig").read()
known = set(re.findall(r"\{ " + TEXT + r", ", read("English.cs")))
missing = set()
for f in sorted(glob.glob("*.cs")):
    t = read(f)
    used = re.findall(r"L\.T\(" + TEXT, t)
    used += re.findall(r'new\[\] ?\{ ?"\w*", ?' + TEXT, t)  # Auswahllisten: Schluessel, Beschriftung
    if f == "Devices.cs": used += re.findall(r'\{ "\w+", ' + TEXT + r" \}", t[t.index("Modes = new"):t.index("static string ModeName")])
    missing |= {(f, x) for x in used if x not in known and re.search(r"[A-Za-zÄÖÜäöü]{2}", x)}
for f, x in sorted(missing): print(f, "|", x)
print(len(missing), "ohne Uebersetzung (gleich geschriebene Woerter brauchen keine)")
