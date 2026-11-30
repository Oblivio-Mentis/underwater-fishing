"""A twin-track production head and the gravity distributor above each pair."""
from forms import *


def head():
    out=[]
    towers=part(out,"Hollow cast press uprights","Compression frame")
    for s in [-1,1]:
        profile=[(.29,-.22),(.37,-.06),(.27,.19),(.19,.38),(.235,.88),(.31,1.12),(.21,1.32),
                 (-.10,1.46),(-.52,1.36),(-.61,.99),(-.58,.21),(-.50,-.27)]
        panel(towers,profile,"X",s*.568,s*.19,"blue","iron")
        panel(towers,[(-.53,.17),(-.49,.96),(-.376,1.214),(-.20,1.258),(-.13,1.14),
                      (-.224,.89),(-.237,.37),(-.28,.227)],"X",s*.767,s*.029,"iron","frame")
        body(towers,(s*.659,-.186,-.13),(.34,.21,.88),"frame")
        for z in [-.42,.16]:
            for x in [s*.59,s*.775]:
                tube(towers,(x,-.081,z),(x,-.054,z),.034,"alloy",sides=6)
        body(towers,(s*.657,.65,.212),(.113,.70,.079),"frame")
        body(towers,(s*.657,.67,.255),(.072,.49,.029),"alloy")
    bridge=part(out,"Bolted bullnose crosshead","Compression frame")
    face=[(-.78,.995),(-.80,1.21),(-.72,1.38),(-.51,1.455),(.47,1.455),(.705,1.389),
          (.787,1.274),(.773,1.075),(.62,1.001),(.37,1.062),(-.35,1.062),(-.61,.957)]
    panel(bridge,face,"Z",-.29,.59,"blue","iron")
    panel(bridge,[(-.611,1.159),(-.576,1.314),(-.397,1.353),(.498,1.353),(.619,1.289),
                  (.586,1.166),(.42,1.131),(-.50,1.137)],"Z",.309,.037,"ivory","alloy")
    body(bridge,(0,1.243,.356),(.72,.12,.023),"frame")
    bridge.beam((-.546,1.047,.308),(.535,1.047,.308),.067,.047,"frame")
    for s in [-1,1]:
        for y in [1.103,1.337]:
            tube(bridge,(s*.659,y,.297),(s*.659,y,.324),.037,"alloy",sides=6)
    inner=part(out,"Floating tool carriage and bearing shoes","Draw head")
    for s in [-1,1]:
        x=.517*s
        disc(inner,(x,.74,-.10),(0,1,0),[(-.37,.056,"iron"),(-.30,.08,"alloy"),(.16,.076,"alloy"),
             (.23,.124,"blue"),(.31,.126,"frame")],12)
        panel(inner,[(-.20,.279),(.14,.195),(.27,.255),(.25,.41),(.115,.501),(-.146,.48)],
              "X",s*.50,s*.073,"ochre","iron")
    roller=part(out,"Knurled upper draw roll","Moving",pivot=(0,.314,.119))
    disc(roller,(0,.314,.119),(1,0,0),[(-.563,.056,"alloy"),(-.482,.059,"frame"),(-.457,.158,"iron"),
         (-.401,.188,"rubber"),(.397,.188,"rubber"),(.46,.16,"alloy"),(.482,.060,"frame"),(.557,.057,"alloy")],14)
    for n in range(11):
        a=n*pi*2/11; q=(0,.314+cos(a)*.187,.119+sin(a)*.187)
        for s in [-1,1]:
            end=(s*.412,.314+cos(a+s*.49)*.186,.119+sin(a+s*.49)*.186)
            roller.beam(q,end,.032,.024,"alloy")
    for xx in [-.23,.23]:
        loop(roller,(xx,.314,.119),(1,0,0),.195,.195,.022,.93,"frame")
    motor=part(out,"Outboard motor saddle and rotary gearbox","Motor room")
    body(motor,(.817,.23,-.238),(.423,.23,.69),"blue")
    disc(motor,(.859,.501,-.29),(0,0,1),[(-.55,.13,"iron"),(-.5,.236,"blue"),(-.43,.252,"frame"),
        (-.335,.225,"blue"),(.23,.207,"blue"),(.281,.227,"iron"),(.402,.18,"blue"),(.463,.11,"alloy")],16)
    for j in range(12):
        a=2*pi*j/12;x=.859+cos(a)*.219;y=.501+sin(a)*.219
        motor.beam((x,y,-.66),(x,y,-.11),.036,.037,"iron")
    body(motor,(.857,.777,-.296),(.255,.158,.26),"ivory")
    pipe(motor,[(.952,.785,-.246),(1.047,.785,-.21),(1.126,.666,-.20),(1.126,.41,-.298),(.985,.348,-.49)],.033,"rubber")
    case=part(out,"Open upper drive guard and brake","Transmission")
    # Three sides of the guard are closed; the operator sees spokes on the safe front face.
    loop(case,(.683,.743,.237),(0,0,1),.328,.328,.24,.86,"blue",20)
    disc(case,(.683,.743,.127),(0,0,1),[(-.075,.315,"frame"),(-.035,.317,"iron"),(.020,.277,"frame")],18)
    for s in [-1,1]:
        case.beam((.683+s*.230,.57,.211),(.729+s*.094,.315,.211),.065,.067,"iron")
    wheel=part(out,"Front flywheel with balance weights","Moving",pivot=(.683,.743,.361))
    loop(wheel,(.683,.743,.361),(0,0,1),.28,.28,.072,.75,"ochre",22)
    loop(wheel,(.683,.743,.394),(0,0,1),.267,.267,.016,.91,"alloy",22)
    for j in range(5):
        a=j*2*pi/5
        wheel.beam((.683+.063*cos(a),.743+.063*sin(a),.371),
                   (.683+.225*cos(a+.41),.743+.225*sin(a+.41),.376),.040,.049,"iron")
    disc(wheel,(.683,.743,.361),(0,0,1),[(-.03,.081,"frame"),(.042,.088,"alloy"),(.069,.048,"frame")])
    body(wheel,(.867,.743,.400),(.061,.10,.027),"ivory")
    lights=part(out,"Oiltight inspection light and service beacon","Indicators")
    for s in [-1,1]:
        body(lights,(s*.345,1.012,.231),(.29,.071,.178),"frame")
        body(lights,(s*.345,.979,.263),(.232,.021,.118),"warm")
    disc(lights,(-.585,1.43,-.10),(0,1,0),[(0,.069,"frame"),(.042,.07,"alloy"),(.070,.055,"warm"),
         (.161,.054,"warm"),(.177,.045,"frame")],12)
    return out


def distributor():
    out=[];bodywork=part(out,"Gravity splitter and bolted inspection hatch","Intake")
    face=[(-.37,.142),(-.411,.069),(-.34,-.162),(-.206,-.257),(.188,-.257),(.346,-.173),
          (.406,.032),(.371,.141),(.28,.191),(-.278,.19)]
    panel(bodywork,face,"Z",-.206,.392,"blue","iron")
    panel(bodywork,[(-.259,.067),(-.243,.109),(.202,.116),(.282,.058),(.237,-.061),(-.221,-.069)],
          "Z",.195,.029,"ivory","alloy")
    for x in [-.298,.298]:
        tube(bodywork,(x,.047,.18),(x,.047,.211),.027,"alloy",sides=6)
    guides=part(out,"Open backed twin delivery chutes","Transfer")
    # The back sheet gives the actual falling catch a contrast background. Both front
    # channels remain open. Scallops and amber wear lips show the two-way division.
    for s in [-1,1]:
        cx=s*.37
        coords=[(.0+s*.021,-.117),(s*.264,-.136),(s*.477,-.51),(s*.555,-.93),
                (s*.538,-1.32),(s*.39,-1.48),(s*.239,-1.353),(s*.213,-.821),(s*.105,-.508)]
        panel(guides,coords,"Z",-.25,.044,"iron","blue")
        # Two formed edges retain fish against the aft bed without enclosing the drop.
        for d in [-1,1]:
            pts=[(s*.14+d*.103,-.192,-.185),(s*.263+d*.123,-.525,-.181),
                 (cx+d*.13,-.888,-.169),(cx+d*.13,-1.327,-.143),(cx+d*.141,-1.428,-.076)]
            pipe(guides,pts,.029,"alloy")
        for y in [-.62,-.93,-1.235]:
            body(guides,(cx,y,-.193),(.208,.039,.061),"blue")
        guides.beam((cx-.114,-1.417,-.093),(cx+.113,-1.417,-.093),.039,.043,"ochre")
    return out
