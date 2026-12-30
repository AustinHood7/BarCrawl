"""Special pieces the wardrobe sells on top of gear.py: same places and sizes (hats: top of a head .235 wide at the origin, faces: between the eyes).
sh ArtSource/PaintedWorld/run.sh pieces.py"""
import sys, pathlib; sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent))
from paintkit import *
start(); F='Interior'; G='PaintedGloss'; L='PaintedGlow'

# ───────── cowboy hat: rolled brim, pinched crown
p=Prop('Int_GCowboy')
n=24; rings=[]
for r0,lift in ((.116,0),(.165,.004),(.215,.016),(.236,.030)):
    rings.append([(r0*.98*cos(2*pi*i/n),-.040+lift*(.25+2.6*abs(cos(2*pi*i/n))**2.2),r0*1.12*sin(2*pi*i/n)) for i in range(n)])
V=[v for r in rings for v in r]+[(x,y-.006,z) for r in rings for x,y,z in r]; m=len(rings)*n; FF=[]
for k in range(len(rings)-1):
    for i in range(n):
        j=(i+1)%n; a,b,c,d=k*n+i,k*n+j,(k+1)*n+j,(k+1)*n+i; FF+=[[a,d,c,b],[m+a,m+b,m+c,m+d]]
p.mesh('8a5a34',V,FF,[.12]*len(V),crease=60)
p.tube('5b371d',[tuple(v) for v in rings[-1]],.007,5,closed=True)
p.lathe(['8a5a34','8a5a34','8a5a34'],(0,-.045,0),[(.120,0),(.116,.070),(.106,.128),(.080,.150)],20,sq=1.12,wear=.2)
for s in (-1,1): p.ball('8a5a34',(.044*s,.098,.0),(.050,.034,.092),12,7,.02,wear=.15)
p.lathe(['3a2114','3a2114'],(0,-.036,0),[(.1235,0),(.1225,.026),(.118,.028)],20,slot=G,sq=1.12); p.box('gold',(.0,-.022,.139),(.040,.028,.008),.003,slot=G)
p.done(F)

# ───────── beer helmet: hard hat, two cans, one straw
p=Prop('Int_GBeerHelmet')
p.ball('f2b51d',(0,-.070,0),(.138,.132,.150),18,10,.0,slot=G,wear=.3,cut=(.5,1)); p.cyl('f2b51d',(0,-.070,.020),.150,.010,20,slot=G,r2=.146)
for x in (-.045,0,.045): p.tube('d99a12',[(x,-.02,.128),(x,.045,.070),(x,.064,0),(x,.045,-.070),(x,-.02,-.128)],.007,5,slot=G)
for s in (-1,1):
    x=.188*s
    p.lathe(['steel','c8322e','white','c8322e','steel'],(x,-.090,.0),[(.028,0),(.034,.010),(.034,.045),(.034,.075),(.034,.112),(.027,.122)],14,slot=G,wear=.2)
    p.ring('black',(x,-.030,0),.036,.005,14,5,slot=G); p.box('black',(.148*s,-.030,0),(.030,.022,.030),.004,slot=G)
    p.tube('9fd8e8',[(x,.030,.0),(x*.98,.060,.030),(.150*s,.020,.110),(.110*s,-.080,.150),(.050*s,-.165,.150),(.0,-.185,.150)],.0055,6,slot=G,wear=0)
p.done(F)

# ───────── monocle on a chain
p=Prop('Int_GMonocle')
p.ring('gold',(.038,-.002,.022),.032,.0055,20,7,rot=(90,0,0),slot=G,wear=.2); p.ball('cfe6ee',(.038,-.002,.020),(.029,.029,.004),12,6,slot=G,wear=0)
p.tube('gold',[(.069,-.010,.020),(.086,-.050,.010),(.094,-.100,-.006),(.092,-.150,-.022),(.100,-.190,-.030)],.0028,5,slot=G)
p.done(F)
finish('Pieces.blend')
