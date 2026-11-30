from forms import *


def locker():
    out=[];rail=part(out,"Stamped dressing station lintel","Housing")
    panel(rail,[(-.50,2.12),(-.54,2.18),(-.48,2.30),(.43,2.30),(.53,2.22),(.49,2.12)],"Z",.358,.048,"blue","frame")
    for s in [-1,1]:
        panel(rail,[(s*.49,2.15),(s*.44,2.15),(s*.39,2.25),(s*.44,2.25)],"Z",.410,.008,"ochre")
    body(rail,(0,2.207,.418),(.47,.128,.024),"frame")
    duty=part(out,"Umbilical test dial and isolator","Pressure service")
    panel(duty,[(-.52,1.52),(-.54,1.76),(-.49,1.84),(-.34,1.81),(-.33,1.56),(-.38,1.50)],"Z",.351,.059,"blue")
    gauge(duty,-.434,1.726,.419,.088)
    disc(duty,(-.432,1.563,.425),(0,0,1),[(0,.052,"frame"),(.035,.047,"ochre"),(.063,.040,"ochre")],8)
    lock=part(out,"Twin air couplings and parked hose","Pressure service")
    for i,y in enumerate([.97,1.14]):
        disc(lock,(-.49,y,.364),(0,0,1),[(0,.054,"frame"),(.036,.06,"alloy"),(.055,.041,"rubber"),(.089,.048,"ochre")],8)
    pipe(lock,[(-.49,1.14,.448),(-.47,1.09,.504),(-.447,.88,.51),(-.46,.79,.49),(-.5,.805,.468),(-.50,.965,.445)],.016,"rubber")
    bag=part(out,"Folded hood in service sling","Personal gear")
    body(bag,(.39,.57,.40),(.215,.28,.143),"canvas",.29)
    panel(bag,[(.284,.61),(.30,.67),(.49,.682),(.493,.594),(.44,.548),(.342,.553)],"Z",.466,.015,"cloth")
    for x in [.33,.453]:
        bag.beam((x,.69,.46),(x,.50,.484),.021,.018,"frame")
        body(bag,(x,.565,.493),(.030,.036,.013),"alloy")
    return out


def service():
    out=[];p=part(out,"Recessed tool chest and drawer faces","Service chest")
    for i in range(3):
        y=.31+.191*i
        body(p,(0,y,.103),(1.69,.168,.082),"blue")
        panel(p,[(-.73,y-.045),(.73,y-.045),(.76,y+.024),(-.73,y+.024)],"Z",.147,.012,"iron")
        p.beam((-.48,y+.018,.177),(.42,y+.018,.177),.028,.028,"alloy")
        body(p,(-.637,y+.009,.168),(.104,.039,.025),"ivory")
    vise=part(out,"Collet and barrel clamp","Inspection tooling")
    for x in [-.88,.82]:
        body(vise,(x,1.115,.16),(.33,.086,.23),"frame")
        panel(vise,[(x-.125,1.13),(x+.125,1.13),(x+.092,1.23),(x+.055,1.24),
                    (x,1.175),(x-.064,1.245),(x-.1,1.23)],"Z",.07,.087,"blue","alloy")
        tube(vise,(x+.123,1.17,.27),(x+.123,1.17,.37),.026,"iron")
        vise.beam((x+.054,1.17,.37),(x+.18,1.17,.37),.013,.019,"ochre")
    return out


def bottles():
    out=[];frame=part(out,"Hinged charging cradle","Structure")
    body(frame,(0,.09,0),(.60,.14,.91),"frame")
    for s in [-1,1]:
        panel(frame,[(.23,.12),(.24,.99),(.18,1.10),(.12,1.08),(.10,.34),(-.17,.23),(-.21,.15)],
              "Z",s*.42,s*.035,"blue","alloy")
    for i,z in enumerate([-.214,.214]):
        bottle=part(out,["Emergency oxygen flask","Mixed gas work flask"][i],"Cylinders")
        disc(bottle,(0,0,z),(0,1,0),[(.13,.098,"frame"),(.17,.153,"iron"),(.22,.157,"ivory"),
            (.84,.157,"ivory"),(.90,.155,"blue"),(.98,.120,"blue"),(1.013,.05,"alloy"),(1.076,.044,"alloy")],14)
        for yy in [.32,.68]:
            loop(bottle,(0,yy,z),(0,1,0),.161,.161,.041,.94,"frame",14)
            body(bottle,(-.15,yy,z),(.043,.058,.085),"ochre")
        loop(bottle,(0,1.11,z),(0,1,0),.085,.085,.015,.70,"ochre",10)
        for a in range(3):
            t=a*pi*2/3
            bottle.beam((0,1.11,z),(.081*cos(t),1.11,z+.081*sin(t)),.014,.015,"ochre")
    valves=part(out,"Pressure reducing manifold","Pressure service")
    pipe(valves,[(0,1.049,-.214),(.091,1.05,-.23),(.14,1.00,-.16),(.14,1.00,.17),(.091,1.048,.22),(0,1.048,.214)],.024,"alloy")
    body(valves,(-.007,.64,0),(.13,.22,.17),"blue")
    hose=[(-.031,1.057,-.20),(-.084,1.055,-.193),(-.144,.90,-.16),(-.14,.59,-.12),(-.113,.53,-.075),(-.062,.60,-.044)]
    pipe(valves,hose,.018,"rubber")
    return out


def vendor():
    out=[];hood=part(out,"Fitted vendor brow and shoulder returns","Cabinet")
    # Baked vendor display occupies x=-.60..+.38, y=-.406..+.605. Only the
    # outer shoulders and roof are dressed; window, selectors and pickup stay clear.
    panel(hood,[(-.76,.96),(-.74,1.075),(-.61,1.14),(.60,1.14),(.75,1.07),(.76,.96),
                (.64,.955),(.54,1.01),(-.52,1.01),(-.65,.958)],"Z",-.06,.14,"blue","alloy")
    for s in [-1,1]:
        panel(hood,[(.12,.94),(.16,.88),(.14,.71),(-.11,.63),(-.39,.72),(-.38,.94)],
              "X",s*.67,s*.064,"blue","frame")
        for y in [.72,.81,.90]:
            hood.beam((s*.733,y,-.22),(s*.733,y+.035,-.058),.014,.022,"alloy")
    rule=part(out,"Crew supply direction plates","Signs")
    body(rule,(0,1.079,.092),(.83,.092,.026),"frame")
    for s in [-1,1]:
        rule.beam((s*.61,1.037,.074),(s*.54,1.099,.074),.034,.036,"ochre")
        rule.beam((s*.51,1.037,.074),(s*.44,1.099,.074),.034,.036,"ochre")
    return out


def crew_hood():
    out=[];housing=part(out,"Numbered canopy and service backbone","Watch identifier")
    panel(housing,[(-.535,2.233),(-.556,2.482),(-.483,2.704),(-.358,2.760),(.373,2.760),(.516,2.665),(.551,2.414),(.507,2.241)],
          "Z",-.315,.715,"blue","iron")
    panel(housing,[(-.463,2.390),(-.481,2.558),(-.374,2.686),(.318,2.686),(.442,2.641),(.477,2.513),(.417,2.385)],
          "Z",.406,.027,"ivory","frame")
    body(housing,(.122,2.358,.433),(.62,.065,.039),"frame")
    for p in [-.442,-.37,-.30]:
        housing.beam((p,2.262,.410),(p+.052,2.348,.413),.032,.023,"ochre")
    hardware=part(out,"Cabinet flying braces and inspection strip","Outfitting")
    for s in [-1,1]:
        panel(hardware,[(-.25,2.284),(-.254,2.56),(.327,2.43),(.484,2.28),(.408,2.183),(.02,2.177)],"X",s*.505,s*.04,"frame","iron")
    body(hardware,(0,2.183,.380),(.805,.072,.161),"frame")
    body(hardware,(0,2.146,.421),(.721,.023,.081),"warm")
    for n in range(5):body(hardware,(-.339+.17*n,2.145,.423),(.020,.028,.087),"iron")
    shoulder=part(out,"Emergency grab and working airline","Service")
    pipe(shoulder,[(.516,1.94,.344),(.512,1.870,.448),(.516,1.753,.523),(.516,1.281,.523),(.512,1.218,.471),(.513,1.15,.346)],.029,"ochre")
    disc(shoulder,(.51,1.946,.353),(0,0,1),[(0,.075,"frame"),(.023,.082,"alloy"),(.045,.055,"ochre")],8)
    pipe(shoulder,[(.516,2.02,.27),(.516,2.12,.22),(.48,2.174,.12),(.379,2.184,-.068)],.022,"rubber")
    return out
