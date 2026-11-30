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
    cushion.loft(rows,lambda j,k:"cloth" if k==1 else "canvas")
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
    pipe(toy,[(-.45,.06,.885),(-.50,.059,.842),(-.49,.07,.799),(-.456,.074,.81),(-.445,.062,.842),(-.48,.071,.858),(-.52,.06,.817),(-.61,.054,.777)],.021,"cloth")
    disc(toy,(-.62,.057,.771),(.81,.03,.58),[(-.086,.015,"iron"),(-.056,.053,"ochre"),(.003,.058,"ochre"),(.054,.044,"ivory"),(.069,.016,"ivory")],10)
    sling=part(out,"Lined salvage pockets at real den slots","Personal effects")
    for sign in [-1,1]:
        z=sign*.428
        # First/second and last two hauled finds occupy this edge of the real pad.
        body(sling,(0,.281,z),(.55,.036,.166),"cloth",.28)
        for x in [-.30,.30]:
            pipe(sling,[(x,.263,z-sign*.064),(x,.308,z),(x*.89,.315,z+sign*.083)],.016,"alloy")
        sling.beam((-.259,.312,z+sign*.08),(.26,.312,z+sign*.08),.023,.029,"blue")
    return out
