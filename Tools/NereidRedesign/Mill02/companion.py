from forms import *


def bedding():
    out=[];shell=part(out,"Riveted berth coaming","Berth")
    def ring(rx,rz,h,n=24):
        return [(cos(t)*rx,h,sin(t)*rz) for t in (i*2*pi/n for i in range(n))]
    shell.loft([ring(.47,.59,.013),ring(.576,.679,.062),ring(.56,.669,.185),ring(.51,.62,.197)],"blue")
    cushion=part(out,"Quilted canvas nest","Bedding")
    stations=[(.505,.614,.157),(.542,.645,.206),(.494,.606,.29),(.382,.475,.268),(.212,.311,.242),(.068,.095,.234)]
    rows=[]
    for rx,rz,h in stations:
        rows.append([(cos(t)*rx,h+.011*sin(5*t+.37)+.009*sin(8*t),sin(t)*rz)
                     for t in (i*pi/12 for i in range(24))])
    # The centre dips lower than the lip; its concave top still faces the ceiling.
    for k,(a,b) in enumerate(zip(rows,rows[1:])):
        for i in range(24):
            j=(i+1)%24;t=(i+.5)*pi/12
            hint=(cos(t),.2,sin(t)) if k<2 else (0,1,0)
            cushion.face("cloth" if k==1 else "canvas",[a[i],a[j],b[j],b[i]],hint)
    cushion.face("canvas",rows[-1],(0,1,0))
    for i in range(24):
        t=2*pi*i/24
        a=(.502*cos(t),.284+.01*sin(5*t),.612*sin(t))
        b=(.499*cos(t+.14),.284+.01*sin(5*(t+.14)),.612*sin(t+.14))
        tube(cushion,a,b,.009,"cloth",sides=5)
    blanket=part(out,"Folded watch blanket","Bedding")
    for i in range(3):
        body(blanket,(.292+.011*i,.266+i*.026,-.16),(.164-.009*i,.037,.52-i*.018),"cloth" if i==1 else "canvas",.32)
    support=part(out,"Berth backrest and nameplate","Wall fittings")
    panel(support,[(-.54,.30),(.52,.30),(.54,.48),(.48,.57),(.09,.58),(-.07,.64),(-.48,.61),(-.56,.50)],
          "X",.515,.049,"blue","alloy")
    panel(support,[(-.304,.46),(.263,.46),(.30,.495),(.258,.572),(-.27,.572),(-.305,.531)],
          "X",.506,-.019,"frame")
    lamp=part(out,"Caged bunk lantern","Wall fittings")
    body(lamp,(.486,.87,.46),(.16,.305,.139),"frame")
    disc(lamp,(.431,.87,.46),(0,1,0),[(-.119,.089,"iron"),(-.092,.088,"warm"),(-.066,.082,"warm"),
         (.060,.082,"warm"),(.090,.09,"iron"),(.107,.097,"blue"),(.122,.069,"blue")],12)
    for i in range(6):
        t=i*pi/3
        lamp.beam((.431+.09*cos(t),.779,.46+.09*sin(t)),(.431+.09*cos(t),.956,.46+.09*sin(t)),.014,.016,"alloy")
    bowl=part(out,"Stamped water bowl","Personal effects")
    bowl.loft([[(x-.255,y,z+.972) for x,y,z in ring(rx,rz,h)] for rx,rz,h in
               [(.15,.16,.013),(.194,.196,.036),(.184,.182,.133),(.155,.154,.14),(.133,.133,.057)]],
              lambda j,k:["rubber","alloy","iron","alloy"][k])
    toy=part(out,"Knotted cord and cork float","Personal effects")
    rope=[(-.326,.322,.119),(-.305,.347,.152),(-.307,.357,.218),(-.352,.340,.243),
          (-.402,.327,.232),(-.410,.337,.179),(-.361,.357,.163),(-.313,.348,.177),(-.329,.328,.226),
          (-.386,.316,.255),(-.415,.302,.300)]
    pipe(toy,rope,.026,"cloth")
    disc(toy,(-.439,.325,.343),(-.23,.08,.91),[(-.133,.025,"frame"),(-.097,.073,"ochre"),
         (-.066,.088,"ochre"),(.018,.092,"ivory"),(.041,.086,"ochre"),(.103,.048,"ochre"),(.124,.018,"frame")],12)
    sling=part(out,"Lined salvage pockets at real den slots","Personal effects")
    for sign in [-1,1]:
        z=sign*.428
        # First/second and last two hauled finds occupy this edge of the real pad.
        body(sling,(0,.281,z),(.55,.036,.166),"cloth",.28)
        for x in [-.30,.30]:
            pipe(sling,[(x,.263,z-sign*.064),(x,.308,z),(x*.89,.315,z+sign*.083)],.016,"alloy")
        sling.beam((-.259,.312,z+sign*.08),(.26,.312,z+sign*.08),.023,.029,"blue")
    return out

def headboard():
    out=[];shell=part(out,"Curved alcove back and stitch board","Berth frame")
    # Loft along the wall; the sculpted near cheeks stay below the bed's viewline.
    footprint=[(-.70,.09),(-.70,.75),(-.59,1.04),(-.39,1.19),(.39,1.19),(.618,1.04),(.715,.748),(.715,.090)]
    panel(shell,footprint,"X",.525,.067,"blue","iron")
    panel(shell,[(-.595,.42),(-.586,.72),(-.46,.904),(-.32,.985),(.31,.985),(.477,.903),(.585,.722),(.584,.414)],
          "X",.515,-.044,"cloth","frame")
    for z in [-.51,-.255,0,.255,.51]:
        shell.beam((.462,.462,z),(.466,.775,z*.87),.018,.027,"canvas")
    tag=part(out,"Enamel berth name and buoy badge","Personal effects")
    panel(tag,[(-.485,.96),(-.492,1.049),(-.405,1.169),(.38,1.169),(.493,1.081),(.489,.964),(.398,.911),(-.379,.911)],
          "X",.449,-.037,"ochre","iron")
    panel(tag,[(-.412,.975),(-.43,1.037),(-.357,1.126),(.351,1.126),(.413,1.067),(.393,.976)],
          "X",.407,-.018,"frame","alloy")
    patch=part(out,"Forward blanket hem and quilt diamonds","Bedding")
    for j in range(-3,4):
        z=j*.126
        pts=[(-.376,.277,z),(-.266,.281,z+.065),(-.152,.268,z+.011),(-.251,.277,z-.065)]
        # Keep the real centre clear for Gosha and the existing collectible sockets.
        patch.face("cloth",pts,(0,1,0))
    for s in [-1,1]:
        patch.beam((-.337,.173,s*.461),(-.436,.218,s*.347),.066,.072,"ochre")
    lantern=part(out,"Arched crown and frosted bunk light","Reading light")
    for z in [-.51,.51]:
        pipe(lantern,[(.553,.92,z),(.552,1.158,z),(.472,1.270,z),(.245,1.270,z),(.171,1.215,z)],.033,"alloy")
    pipe(lantern,[(.17,1.218,-.52),(.17,1.218,.52)],.045,"frame")
    body(lantern,(.168,1.183,0),(.102,.074,.846),"blue")
    body(lantern,(.158,1.142,0),(.080,.028,.768),"warm")
    return out
