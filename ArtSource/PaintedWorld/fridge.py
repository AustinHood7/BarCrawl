"""The crew's fridge (CrewHouse.cs hangs the photos on it). Metres, front = +z, back on z=0, door face at z=.72.
sh ArtSource/PaintedWorld/run.sh fridge.py"""
import sys, pathlib; sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent))
from paintkit import *
start(); F='Interior'; G='PaintedGloss'; L='PaintedGlow'
p=Prop('Int_HFridge')
p.box('mint',(0,1.0,.33),(1.0,1.86,.62),.07,slot=G,wear=.7)
for x in (-.4,.4): p.box('iron',(x,.04,.33),(.12,.09,.5),.01)
p.box('dark' if 'dark' in C else 'black',(0,.10,.64),(.88,.07,.05),.006)
p.box('mint',(0,.76,.68),(.96,1.20,.08),.035,slot=G,wear=.5); p.box('mint',(0,1.64,.68),(.96,.52,.08),.035,slot=G,wear=.5)
p.box('cream',(0,1.375,.655),(.94,.02,.06),.004)
for y,h in ((1.10,.30),(1.55,.22)): p.box('steel',(.425,y,.755),(.035,h,.03),.012,slot=G); p.box('steel',(.425,y+h*.42,.735),(.03,.04,.05),.006,slot=G); p.box('steel',(.425,y-h*.42,.735),(.03,.04,.05),.006,slot=G)
p.box('brass',(-.30,1.41,.725),(.20,.035,.012),.004,slot=G)
# on top: a pizza box, a dead plant and the good cereal
p.box('sand' if 'sand' in C else 'tan' if 'tan' in C else 'cream',(-.18,1.955,.34),(.46,.05,.46),.004,(0,9,0)); p.box('red',(-.18,1.982,.34),(.24,.004,.24),.001,(0,9,0))
p.box('ochre',(.24,2.07,.30),(.22,.29,.08),.006,(0,-14,0)); p.box('red',(.243,2.09,.342),(.15,.10,.008),.002,(0,-14,0))
p.lathe(['rust','rust','deep'],(.38,1.93,.46),[(.05,0),(.065,.10),(.055,.10)],10)
for a in range(5): p.tube('wood',[(.38,2.02,.46),(.38+.05*cos(a*1.3),2.10,.46+.05*sin(a*1.3)),(.38+.11*cos(a*1.3),2.07,.46+.09*sin(a*1.3))],.006,5)
p.done(F)
finish('Fridge.blend')
