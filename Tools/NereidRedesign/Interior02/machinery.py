from forge import *
from math import sin, cos, tau

def bench():
    col=module('CalibrationBench')
    foot=Part(col,'Cast open trestles')
    outline=[(-.37,.05),(.35,.05),(.34,.15),(.26,.28),(.30,.67),(.39,.72),(.36,.82),(-.36,.82),(-.38,.71),(-.18,.64),(-.16,.25),(-.36,.18)]
    for x in [-1.10,1.10]:
        foot.extrude('EnamelAtlantic',(x,0,0),Y,Z,outline,.24)
        foot.plate('BilgeSteel',(x,0,.051),.39,.84,.091,(X,Y),.052)
        bolts(foot,[(x+i*.15,j*.326,.097) for i in [-1,1] for j in [-1,1]],.026,d=Z)
    foot.beam('BilgeSteel',(-1.11,.18,.44),(1.11,.18,.44),.14,.13)
    foot.made()
    bed=Part(col,'Machined bed and detachable swarf tray')
    bed.plate('BilgeSteel',(0,0,.809),2.85,.88,.118,(X,Y),.098)
    bed.plate('CastEdge',(0,0,.881),2.81,.84,.045,(X,Y),.085)
    bed.plate('BootRubber',(-.35,.0,.912),1.55,.61,.018,(X,Y),.055)
    bed.frame('EnamelAtlantic',(-.14,-.397,.706),1.04,.142,.86,.074,.092,chamfer=.037)
    bed.plate('BootRubber',(-.14,-.381,.706),.89,.092,.023)
    for x in [-1.29,1.29]:
        for y in [-.30,.30]: bed.pin('CastEdge',(x,y,.9),(x,y,.914),.030,6)
    bed.made()
    return col

def vise():
    col=module('PressureVise')
    casting=Part(col,'Vice - swivel body')
    casting.turn('BilgeSteel',(0,0,.005),(0,0,.102),[(0,.213),(.25,.243),(.66,.237),(.81,.183),(1,.172)],16)
    casting.extrude('EnamelAtlantic',(0,0,0),X,Z,[(-.29,.095),(.27,.095),(.294,.13),(.256,.229),(.13,.257),(-.117,.245),(-.24,.189)],.235)
    for x in [-.176,.176]: casting.pin('CastEdge',(x,-.082,.075),(x,-.082,.117),.029,6)
    casting.made()
    jaw=Part(col,'FixedJaw',.006)
    jaw.extrude('EnamelAtlantic',(0,0,0),X,Z,[(.097,.167),(.269,.15),(.273,.265),(.245,.315),(.263,.397),(.119,.397),(.119,.318),(.074,.258)],.253)
    jaw.plate('CastEdge',(.117,0,.363),.296,.081,.028,(Y,Z),.008)
    jaw.made()
    sliding=Part(col,'Sliding jaw and polished dovetail',.005)
    sliding.plate('CastEdge',(-.147,0,.229),.36,.109,.079,(X,Y),.014)
    sliding.extrude('HandleOchre',(0,0,0),X,Z,[(-.31,.15),(-.192,.151),(-.164,.202),(-.169,.285),(-.105,.34),(-.109,.396),(-.225,.396),(-.239,.343),(-.278,.306)],.241)
    sliding.plate('CastEdge',(-.108,0,.368),.293,.070,.025,(Y,Z),.008)
    sliding.made()
    screw=Part(col,'Sliding tommy bar and spindle',.002)
    screw.turn('CastEdge',(-.405,0,.194),(-.156,0,.194),[(0,.055),(.16,.073),(.32,.073),(.38,.046),(1,.043)],12)
    p,q=(-.37,-.155,.13),(-.37,.145,.254)
    screw.pin('CastEdge',p,q,.017)
    for a,b in [(p,(-.37,-.123,.143)),(q,(-.37,.116,.242))]: screw.pin('BootRubber',a,b,.029)
    screw.made()
    return col

def fieldstrip():
    col=module('HarpoonFieldstrip')
    kit=Part(col,'Disassembled speargun barrel and action',.002)
    kit.turn('BilgeSteel',(-.576,.087,.109),(.64,.087,.109),[(0,.079),(.09,.093),(.29,.082),(.35,.057),(.9,.043),(.92,.063),(.98,.062),(1,.045)],12,.025)
    for x in [-.419,-.293,.392]:
        kit.turn('CastEdge',(x-.021,.087,.109),(x+.021,.087,.109),[(0,.067),(.18,.087),(.8,.085),(1,.065)],12,.038)
    kit.extrude('BootRubber',(0,.087,0),X,Z,[(-.491,.111),(-.273,.111),(-.304,.071),(-.390,.034),(-.447,.020),(-.465,.036)],.104)
    kit.made()
    spool=Part(col,'Line drum and wound braided cord',.0015)
    x,y,z=-.35,-.164,.094
    spool.turn('HandleOchre',(x-.120,y,z),(x+.120,y,z),[(0,.096),(.08,.113),(.16,.106),(.20,.052),(.82,.052),(.86,.106),(.93,.113),(1,.095)],16,.029)
    pts=[]
    for i in range(121):
        t=i/120
        pts.append((x-.079+.158*t,y+.067*cos(tau*8*t),z+.067*sin(tau*8*t)))
    spool.tube('BootRubber',pts,.014,6)
    spool.tube('BootRubber',[(x+.080,y+.067,z),(x+.142,y+.078,z-.038),(x+.241,y+.056,.025),(x+.32,y+.068,.017)],.010,6)
    spool.made()
    rack=Part(col,'Slotted carrier and spare spear points',.0015)
    for x in [.076,.36]: rack.plate('EnamelAtlantic',(x,-.146,.025),.055,.26,.042,(X,Y),.016)
    for y in [-.221,-.152,-.082]:
        rack.turn('CastEdge',(.006,y,.058),(.591,y,.058),[(0,.025),(.13,.025),(.18,.015),(.78,.014),(.83,.031),(.99,.003),(1,.002)],8)
    rack.made()
    return col

def locker():
    col=module('PartsLocker')
    case=Part(col,'Battered corners and cabinet carcase')
    case.plate('BilgeSteel',(0,0,.718),.667,1.42,.553,chamfer=.068)
    case.frame('EnamelAtlantic',(0,-.277,.731),.646,1.38,.548,1.242,.096,chamfer=.042)
    case.plate('BootRubber',(0,-.270,.73),.545,1.235,.033)
    case.made()
    drawers=Part(col,'Parts drawers lift latches and vent punch',.003)
    for i,h in enumerate([.25,.25,.17,.17,.16]):
        z=[.252,.519,.739,.922,1.101][i]
        drawers.plate('EnamelAtlantic',(0,-.322,z),.511,h,.079,chamfer=.018)
        drawers.plate('ShadowBore',(0,-.368,z+.01),.194,.049,.014,chamfer=.008)
        drawers.beam('CastEdge',(-.091,-.384,z+.029),(.091,-.384,z+.029),.018,.017)
        if i<2: drawers.plate('LampBone',(-.145,-.368,z-.034),.10,.033,.009)
    for x in [-.156,-.103,-.05,.003,.056,.109,.162]: drawers.plate('ShadowBore',(x,-.323,1.305),.023,.087,.025,chamfer=.009)
    drawers.made()
    return col

def bezel():
    col=module('MonitorCoaming')
    case=Part(col,'Machined display coaming',.003)
    case.frame('EnamelAtlantic',(0,.047,0),1.189,1.24,1.032,1.045,.115,chamfer=.043)
    case.frame('BilgeSteel',(0,-.017,0),1.128,1.152,1.013,1.018,.041,chamfer=.021)
    for x in [-.551,.551]:
        bolts(case,[(x,-.034,y) for y in [-.51,-.21,.21,.51]],.012)
    case.made()
    return col

def helmseat():
    col=module('PilotSeat')
    foot=Part(col,'Seat height column and suspension yoke')
    foot.turn('BilgeSteel',(0,0,.009),(0,0,.533),[(0,.211),(.09,.217),(.16,.154),(.20,.105),(.78,.092),(.83,.133),(.96,.133),(1,.153)],14)
    for x in [-.238,.238]:
        foot.extrude('EnamelAtlantic',(x,0,0),Y,Z,[(-.214,.54),(.215,.54),(.265,.655),(.24,.886),(.161,.83),(.138,.655),(-.193,.626)],.078)
        foot.pin('CastEdge',(x-.041,.209,.741),(x+.041,.209,.741),.052,12)
    foot.made()
    seat=Part(col,'Upholstered rolled cushions and side bolsters',.011)
    seat.plate('BootRubber',(0,-.034,.617),.45,.492,.118,(X,Y),.078)
    for x in [-.184,.184]:
        seat.extrude('BootRubber',(x,0,0),Y,Z,[(-.25,.611),(.16,.611),(.191,.68),(.152,.718),(-.151,.701),(-.224,.669)],.080)
    seat.extrude('BootRubber',(0,0,0),Y,Z,[(.149,.671),(.246,.664),(.324,1.105),(.284,1.192),(.204,1.187),(.218,1.061),(.181,.87)],.445)
    for x in [-.23,.23]:
        seat.extrude('EnamelAtlantic',(x,0,0),Y,Z,[(.207,.719),(.263,.704),(.351,1.12),(.312,1.188),(.286,1.17)],.041)
        seat.beam('CastEdge',(x,.17,.776),(x,-.079,.806),.039,.047)
        seat.plate('BootRubber',(x,-.088,.812),.091,.239,.052,(X,Y),.035)
    seat.made()
    from watch_instruments import seat_cap
    seat_cap(col)
    return col

def wheelhouse():
    col=module('HelmWing')
    shell=Part(col,'Folded sloping chart pedestal')
    profile=[(-.335,.047),(.302,.047),(.32,.21),(.351,.914),(.305,1.03),(.158,1.046),(-.404,.845),(-.425,.733),(-.126,.654),(-.094,.295),(-.301,.207)]
    shell.extrude('EnamelAtlantic',(0,0,0),Y,Z,profile,1.55)
    shell.plate('BilgeSteel',(0,0,.037),1.58,.699,.064,(X,Y),.068)
    shell.plate('BootRubber',(0,-.129,.466),1.18,.328,.035,chamfer=.052)
    shell.beam('CastEdge',(-.74,-.409,.80),(.74,-.409,.80),.034,.049)
    shell.made()
    chart=Part(col,'Survey chart enamelled linework',.001)
    a=X; b=Vector((0,.942,.336)).normalized(); up=Vector(a).cross(b)
    c=Vector((-.083,-.080,.962))
    chart.plate('BilgeSteel',c,1.16,.482,.032,(a,b),.058)
    chart.plate('GaugeGlaze',c+up*.023,1.076,.425,.025,(a,b),.046)
    for i in range(4):
        coords=[]
        for j,z in enumerate([-.14,-.075,-.035,.018,.070,.121,.151]):
            x=-.382+i*.21+sin(j*1.35+i*.82)*.038
            coords.append(c+Vector(a)*x+b*z+up*.039)
        chart.tube('CastEdge',coords,.006,5)
    marks=[(-.433,-.101),(-.213,-.059),(-.054,.021),(.111,.039),(.364,.148)]
    route=[c+Vector(a)*x+b*y+up*.047 for x,y in marks]
    chart.tube('HandleOchre',route,.006,5)
    for m in route: chart.pin('MarkingIvory',m,m+up*.006,.012,8)
    for y in [-.11,.02,.15]:
        pt=c+Vector(a)*.692+b*y
        chart.pin('BootRubber',pt,pt+up*.063,.045,12)
    chart.made()
    return col

def reaction_shoe():
    col=module('GraftTrunnion')
    body=Part(col,'Duplex containment clevis',.013)
    outline=[(-.53,-.265),(-.38,-.422),(.16,-.422),(.508,-.117),(.476,.185),(.234,.411),(-.112,.398),(-.443,.196)]
    for y in [.106,-.106]:
        body.extrude('EnamelAtlantic',(0,y,0),X,Z,outline,.145)
    body.plate('BilgeSteel',(0,.186,-.08),1.16,.917,.153,chamfer=.117)
    body.turn('CastEdge',(0,.09,0),(0,-.221,0),[(0,.226),(.49,.226),(.64,.251),(1,.251)],16,.132)
    body.turn('BilgeSteel',(0,-.183,0),(0,-.256,0),[(0,.171),(.6,.174),(1,.147)],14)
    body.pin('HandleOchre',(0,-.249,0),(0,-.288,0),.094,6)
    bolts(body,[(x,-.174,z) for x,z in [(-.326,-.164),(-.284,.146),(.205,.224),(.264,-.153)]],.043)
    body.made()
    return col

def tank_light():
    col=module('TankPrism')
    box=Part(col,'Recessed glass-edge flood unit',.004)
    box.plate('BilgeSteel',(0,0,0),.367,.154,.205,chamfer=.040)
    box.frame('CastEdge',(0,-.102,0),.325,.135,.255,.083,.026,chamfer=.027)
    box.plate('SignalIce',(0,-.094,0),.262,.092,.025,chamfer=.022)
    for x in [-.064,.064]: box.beam('BilgeSteel',(x,-.116,-.051),(x,-.116,.050),.010,.022)
    box.made()
    return col

def equipment():
    from architectural import jaw_quadrant, wall_panel, navhood, deck_tile
    from watch_instruments import trace_recorder, azimuth
    return [bench(),vise(),fieldstrip(),locker(),bezel(),helmseat(),wheelhouse(),reaction_shoe(),tank_light(),
            jaw_quadrant(),wall_panel(),navhood(),deck_tile(),trace_recorder(),azimuth()]
