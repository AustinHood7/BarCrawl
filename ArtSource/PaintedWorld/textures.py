"""Tiling hand-painted textures for BarCrawl/PaintedWorld: brush patches and the three painted walls.
blender-launcher -b --factory-startup --python-exit-code 1 --python ArtSource/PaintedWorld/textures.py"""
import bpy, pathlib
import numpy as np
out=pathlib.Path(__file__).resolve().parents[2]/'Assets/Resources/CityProps/Textures'
N=1024
Y,X=np.mgrid[0:N,0:N]/N
def cells(count,seed,angle=.5,stretch=2.2,wobble=.0):
    """Angular brush cells: jittered seeds, each with its own direction and a squarish metric. Tiles."""
    r=np.random.default_rng(seed); g=int(round(count**.5)); best=np.full((N,N),9.,np.float32); idx=np.zeros((N,N),np.int32); second=best.copy()
    w=1/g; m=int(N*w*2.1)
    for k in range(g*g):
        cx=((k%g)+r.random())*w; cy=((k//g)+r.random())*w; a=(r.random()-.5)*np.pi*angle*2; s=r.uniform(1.2,stretch); z=r.uniform(.8,1.2)
        ix=(int(cx*N)+np.arange(-m,m))%N; iy=(int(cy*N)+np.arange(-m,m))%N
        dx=np.arange(-m,m)/N; dy=dx[:,None]
        u=dx*np.cos(a)+dy*np.sin(a); v=-dx*np.sin(a)+dy*np.cos(a)
        d=(np.maximum(abs(u)/s,abs(v))*.75+(abs(u)/s+abs(v))*.25)*z*g
        S=np.ix_(iy,ix); b=best[S]; hit=d<b
        second[S]=np.where(hit,b,np.minimum(second[S],d)); best[S]=np.where(hit,d,b); idx[S]=np.where(hit,k,idx[S])
    return idx,second-best,r.random(g*g)
def noise(seed,octaves=(4,8,16,32)):
    r=np.random.default_rng(seed); t=np.zeros((N,N)); amp=1
    for o in octaves:
        g=r.random((o,o)); x=X*o; y=Y*o; i=x.astype(int); j=y.astype(int); fx=x-i; fy=y-j; fx=fx*fx*(3-2*fx); fy=fy*fy*(3-2*fy)
        t+=amp*((g[j,i]*(1-fx)+g[j,(i+1)%o]*fx)*(1-fy)+(g[(j+1)%o,i]*(1-fx)+g[(j+1)%o,(i+1)%o]*fx)*fy); amp*=.55
    return (t-t.min())/(t.max()-t.min())
def save(name,rgb):
    if rgb.ndim==2: rgb=np.repeat(rgb[...,None],3,2)
    im=bpy.data.images.new(name,N,N); im.colorspace_settings.name='sRGB'
    px=np.ones((N,N,4),np.float32); px[...,:3]=np.clip(rgb,0,1); im.pixels.foreach_set(px.ravel())
    im.filepath_raw=str(out/(name+'.png')); im.file_format='PNG'; im.save(); print(name)
def normal(name,h,strength):
    dx=(np.roll(h,-1,1)-np.roll(h,1,1))*strength; dy=(np.roll(h,-1,0)-np.roll(h,1,0))*strength
    n=np.dstack([-dx,-dy,np.ones_like(h)]); n/=np.linalg.norm(n,axis=2,keepdims=True); save(name,n*.5+.5)

i1,e1,t1=cells(90,1); i2,e2,t2=cells(420,2); i3,e3,t3=cells(1600,3)
bristle=noise(5,(64,128,256))
tone=.6*t1[i1]+.4*t2[i2]
chips=np.clip(.55*noise(9,(8,16,32))+.45*t3[i3],0,1)
rank=lambda a:(np.argsort(np.argsort(a.ravel(),kind='stable'),kind='stable')/a.size).reshape(a.shape)
patches=np.dstack([rank(tone+1e-3*bristle)*.8+.1,.35*t3[i3]+.65*bristle,rank(chips)])
save('Tex_Patches',patches)

# Brick, 2 m tile: 6 chunky bricks by 14 courses, every one painted on its own.
rows,cols=14,6; r=np.random.default_rng(21)
wx=X+(noise(31,(8,16))-.5)*.006; wy=Y+(noise(32,(8,16))-.5)*.006
row=np.floor(wy*rows).astype(int)%rows; fy=wy*rows-np.floor(wy*rows)
sx=wx*cols+(row%2)*.5; col=np.floor(sx).astype(int)%cols; fx=sx-np.floor(sx)
bt=r.random((rows,cols))[row,col]; warm=r.random((rows,cols))[row,col]
ex=np.minimum(fx,1-fx)*2/cols; ey=np.minimum(fy,1-fy)*2/rows                    # metres to the brick's edge
edge=np.minimum(ex,ey); face=np.clip((edge-.007)/.006,0,1)
val=.50+.19*(bt-.5)+.15*(t2[i2]-.5)+.10*(t3[i3]-.5)
val+=.10*np.clip((fy-.72)/.28,0,1)-.09*np.clip((.25-fy)/.25,0,1)                  # painted light from above
rgb=np.dstack([val*(1+.10*(warm-.5)),val*(.97-.05*(warm-.5)),val*(.95-.16*(warm-.5))])
chip=((edge<.026)&(rank(chips)>.86)&(face>.5)); rgb[chip]=np.array([.86,.60,.36])*(.8+.4*t3[i3][chip])[:,None]
mortar=np.array([.30,.27,.27])*(.8+.4*t3[i3])[...,None]
save('Tex_PaintBrick',rgb*face[...,None]+mortar*(1-face)[...,None])
normal('Tex_PaintBrick_N',face*.9+.10*t2[i2]+.05*t3[i3],2.2)

# Plaster, 4 m: broad trowel patches, a few places where it fell off and the lath shows.
base=.56+.16*(t1[i1]-.5)+.10*(t2[i2]-.5)+.04*(bristle-.5)
f=noise(41,(3,6,12,24)); hole=f>.955; lip=(f>.94)&~hole
rgb=np.dstack([base*1.01,base,base*.97])
bricks=np.where(face>.5,.46+.2*(bt-.5),.27)
rgb[hole]=(np.dstack([bricks*1.15,bricks*.8,bricks*.66]))[hole]; rgb[lip]=[.80,.66,.48]
save('Tex_PaintPlaster',rgb); normal('Tex_PaintPlaster_N',np.where(hole,.2+.2*face,.8)+.08*t2[i2]+.05*t1[i1],2.)

# Concrete, 3.2 m: two pours of panels with rust weeping from the ties.
gx=X*2%1; gy=Y*2%1; j=np.minimum(np.minimum(gx,1-gx),np.minimum(gy,1-gy))*1.6; seam=np.clip((j-.008)/.008,0,1)
panel=r.random((2,2))[(Y*2).astype(int)%2,(X*2).astype(int)%2]
base=.55+.08*(panel-.5)+.15*(t1[i1]-.5)+.12*(t2[i2]-.5)
rgb=np.dstack([base,base,base*1.0])
for cx in (.2,.8):
    for cy in (.24,.76):
        d=np.hypot(gx-cx,gy-cy); rgb[d<.014]=[.2,.18,.17]
        run=np.clip(1-abs(gx-cx+.012*np.sin(gy*40))/.022,0,1)*np.clip(1-(cy-gy)/.2,0,1)*(gy<cy)*(.4+.6*t3[i3])
        rgb=rgb*(1-.55*run[...,None])+np.array([.62,.36,.18])*.55*run[...,None]
save('Tex_PaintConcrete',rgb*seam[...,None]+.26*(1-seam)[...,None]); normal('Tex_PaintConcrete_N',seam*.8+.08*t2[i2],2.)
