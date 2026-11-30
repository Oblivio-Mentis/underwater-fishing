from forms import *


def lane():
    parts=[]
    shell=part(parts,"Folded conveyor cassette","Bed")
    # Enclosed side trusses are deepest under the end bearings and relieved along
    # the operator's sightline. The actual moving tread lies at y=-.045.
    outline=[(.24,-.13),(.16,-.057),(-.21,-.065),(-.32,-.11),(-2.40,-.11),(-2.54,-.067),
             (-2.83,-.065),(-2.91,-.16),(-2.85,-.33),(-2.54,-.35),(-2.33,-.27),(-.28,-.27),(.16,-.30)]
    for s in (-1,1):
        panel(shell,outline,"X",s*.292,s*.028,"blue","alloy")
        p=part(parts,("Port" if s<0 else "Starboard")+" removable take-up cover","Service")
        panel(p,[(.16,-.116),(.10,-.083),(-.20,-.084),(-.26,-.14),(-.20,-.23),(.11,-.236)],
              "X",s*.323,s*.014,"ochre","frame")
        for z in [.088,-.17,-2.59,-2.79]:
            tube(p,(s*.322,-.17,z),(s*.352,-.17,z),.025,"alloy",sides=6)
        for z in [-.58,-1.43,-2.24]:
            panel(p,[(z+.095,-.155),(z+.07,-.137),(z-.073,-.14),(z-.088,-.16),
                     (z-.065,-.189),(z+.076,-.185)],"X",s*.324,s*.008,"rubber")
    under=part(parts,"Lower return belt","Bed")
    body(under,(0,-.239,-1.34),(.495,.032,2.80),"rubber")
    for z in [-.48,-1.31,-2.25]:tube(under,(-.29,-.246,z),(.29,-.246,z),.044,"alloy")
    roller=part(parts,"Take-up drum","Moving",pivot=(0,-.144,.118))
    disc(roller,(0,-.144,.118),(1,0,0),[(-.318,.042,"frame"),(-.267,.042,"iron"),(-.253,.091,"alloy"),
         (-.22,.097,"rubber"),(.22,.097,"alloy"),(.254,.091,"iron"),(.267,.042,"frame"),(.318,.042,"frame")])
    for k in [-.19,-.13,-.07,.0,.07,.13,.19]:
        loop(roller,(k,-.144,.118),(1,0,0),.099,.099,.017,.91,"iron",12)
    foot=part(parts,"Pressed trestle with cleanout apertures","Structure")
    for z in [-.28,-2.35]:
        for s in [-1,1]:
            foot.beam((s*.212,-.56,z+.025),(s*.249,-.293,z-.023),.068,.076,"blue")
            body(foot,(s*.21,-.55,z+.026),(.17,.035,.16),"frame")
        foot.beam((-.21,-.39,z),(.21,-.39,z),.052,.06,"alloy")
    rail=part(parts,"Catch guides","Bed")
    for s in [-1,1]:
        pipe(rail,[(s*.279,-.035,.08),(s*.28,.018,-.12),(s*.28,.027,-.31),
                   (s*.28,.024,-2.0),(s*.26,.012,-2.48),(s*.235,.054,-2.76)],.022,"alloy")
        for z in [-.28,-1.38,-2.20]:rail.beam((s*.306,-.109,z),(s*.28,.016,z),.031,.04,"frame")
    return parts


def flight():
    out=[];p=part(out,"Segmented belt flight","Cleat",pivot=(0,0,0))
    for s in [-1,1]:
        p.beam((s*.223,0,-.013),(s*.023,0,.025),.024,.019,"rubber")
    body(p,(0,.001,.027),(.046,.018,.028),"ochre")
    return out


def press():
    out=[];skid=part(out,"Inclined reduction casings","Structure")
    # Origin at the real cutter axis. Front (positive z) remains open.
    outline=[(.28,-.25),(.37,-.15),(.32,.04),(.19,.13),(-.03,.17),(-.22,.10),
             (-.34,-.07),(-.29,-.28),(-.15,-.34),(.14,-.34)]
    for s in [-1,1]:
        panel(skid,outline,"X",s*.713,s*.063,"blue","frame")
        disc(skid,(s*.769,0,0),(s,0,0),[(0,.16,"frame"),(.018,.17,"ivory"),(.036,.13,"alloy"),(.049,.082,"frame")])
        for k in range(4):
            a=pi*.25+k*pi*.5;y=.11*sin(a);z=.11*cos(a)
            tube(skid,(s*.804,y,z),(s*.819,y,z),.015,"frame",sides=6)
    cover=part(out,"Hinged rear splash bonnet","Service")
    for level,width,rise in [(-.57,1.38,.11),(-.34,1.32,.23)]:
        panel(cover,[(-width/2,.01),(-width/2,rise-.034),(-width/2+.08,rise),(.46,rise+.01),
                     (width/2,rise-.05),(width/2,.01)],"Z",level,.046,"blue","alloy")
    for s in [-1,1]:
        cover.beam((s*.59,.12,-.61),(s*.59,.22,-.31),.075,.085,"iron")
        pipe(cover,[(s*.59,.14,-.53),(s*.59,.246,-.45),(s*.59,.254,-.29)],.022,"ochre")
    cutting=part(out,"Infeed scoring spindle","Moving",pivot=(0,0,0))
    cutter(cutting,(0,0,0),False)
    returning=part(out,"Countercut spindle","Moving",pivot=(0,-.076,-.17))
    cutter(returning,(0,-.076,-.17),True)
    motor=part(out,"Right angle gearcase and oil sump","Drive")
    # Boxed drive housing on the outer cheek with a service plug and fluted
    # longitudinal motor. Keep both components below the line of sight.
    panel(motor,[(.41,-.19),(.46,-.09),(.36,.036),(.18,.062),(.06,.01),(-.02,-.14),
                 (.08,-.24),(.32,-.26)],"X",-.71,-.12,"blue","iron")
    disc(motor,(-.65,-.18,-.31),(0,0,1),[(-.39,.085,"iron"),(-.35,.145,"blue"),(-.29,.14,"frame"),
         (.04,.127,"blue"),(.09,.11,"iron"),(.18,.08,"frame")])
    for i in range(8):
        a=2*pi*i/8;x=-.65+cos(a)*.137;y=-.18+sin(a)*.137
        motor.beam((x,y,-.57),(x,y,-.29),.028,.034,"blue")
    fan=part(out,"Motor impeller","Moving",pivot=(-.65,-.18,-.707))
    for i in range(5):
        ang=2*pi*i/5
        fan.beam((-.65+cos(ang)*.020,-.18+sin(ang)*.020,-.707),
                 (-.65+cos(ang+.43)*.091,-.18+sin(ang+.43)*.091,-.707),.028,.019,"alloy")
    back=part(out,"Terminal block and conduit","Drive")
    body(back,(-.63,-.032,-.44),(.16,.077,.18),"ivory")
    pipe(back,[(-.71,-.01,-.46),(-.77,-.01,-.49),(-.80,-.17,-.58),(-.75,-.30,-.67)],.022,"rubber")
    light=part(out,"Process signal lens","Indicators",pivot=(.66,.139,.12))
    body(light,(.66,.139,.12),(.075,.051,.16),"cyan")
    return out


def cutter(p,pivot,reverse):
    x,y,z=pivot; tube(p,(-.71,y,z),(.71,y,z),.069,"frame",sides=12)
    for i in range(12):
        k=-.646+i*.117+(.023 if reverse else 0)
        rows=[]
        for width in [-.020,.022]:
            row=[]
            for j in range(12):
                a=2*pi*j/12+i*.32+(.19 if reverse else 0);r=.128 if j%2==0 else .083
                row.append((k+width,y+sin(a)*r,z+cos(a)*r))
            rows.append(row)
        p.loft(rows,lambda j,i:"alloy" if j%2==0 else "iron")
        tube(p,(k-.039,y,z),(k-.023,y,z),.083,"blue",sides=8)


def inlet():
    out=[];p=part(out,"Split discharge bell","Spill head",pivot=(0,0,0))
    # A forked sheet-metal transition with an open bottom and visible rolled lip.
    rows=[(.20,.21,.18),(.025,.245,.19),(-.17,.31,.17),(-.21,.34,.162)]
    for i,((h,w,d),(h2,w2,d2)) in enumerate(zip(rows,rows[1:])):
        for sign in [-1,1]:
            p.face("blue" if i==1 else "iron",[(sign*w,h,-d),(sign*w,h,d),(sign*w2,h2,d2),(sign*w2,h2,-d2)],(sign,0,0))
            p.face("frame" if i==1 else "alloy",[(-w,h,sign*d),(w,h,sign*d),(w2,h2,sign*d2),(-w2,h2,sign*d2)],(0,0,sign))
    for s in [-1,1]:
        p.beam((s*.31,-.212,-.17),(s*.31,-.212,.17),.032,.040,"ochre")
    p.beam((0,-.175,-.16),(0,-.175,.16),.023,.05,"alloy")
    return out


def tray():
    parts=[];p=part(parts,"Fraction pan and inspection lip","Discharge",pivot=(0,0,0))
    # Face the service aisle, leave the volume above the real fraction socket open.
    base=[(-.17,-.22),(.17,-.22),(.20,-.16),(.20,.13),(.14,.195),(-.14,.195),(-.20,.13),(-.20,-.16)]
    panel(p,base,"Y",-.053,.031,"blue","frame")
    for s in [-1,1]:p.beam((s*.181,-.017,-.18),(s*.184,.038,.14),.031,.065,"alloy")
    body(p,(0,.003,-.208),(.325,.061,.047),"ochre")
    return parts
