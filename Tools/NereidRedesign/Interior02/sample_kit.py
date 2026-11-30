from math import sin, cos, radians
from forge import *

def pressure_hatch():
    col=module('DoggedHatch')
    skin=Part(col,'Pressed access lid')
    skin.plate('BilgeSteel',(0,0,0),1.17,.82,.11,chamfer=.13)
    skin.frame('BootRubber',(0,-.069,0),1.08,.74,.985,.649,.045,chamfer=.114)
    skin.plate('EnamelAtlantic',(0,-.098,0),.987,.651,.052,chamfer=.104)
    skin.plate('EnamelAtlantic',(0,-.136,0),.85,.53,.048,chamfer=.09)
    skin.plate('LampBone',(-.13,-.165,.09),.34,.073,.009,chamfer=.006)
    skin.made()
    fix=Part(col,'Lid hinge and captive dogs',.003)
    for x in [-.34,.34]:
        fix.pin('CastEdge',(x-.085,-.077,.33),(x+.085,-.077,.33),.038)
        for sx in [x-.107,x+.107]: fix.plate('BilgeSteel',(sx,-.068,.336),.041,.159,.061)
    for x in [-.48,.48]:
        fix.pin('CastEdge',(x,-.132,-.155),(x,-.187,-.155),.048)
        fix.beam('HandleOchre',(x,-.18,-.155),(x+(.075 if x>0 else -.075),-.18,-.267),.045,.042)
    bolts(fix,[(x,-.067,z) for x in [-.51,.51] for z in [-.265,.265]],.021)
    fix.made()
    return col

def utility_lamp():
    col=module('GuardLamp')
    shell=Part(col,'Marine light alloy housing')
    shell.plate('BilgeSteel',(0,0,0),.72,.285,.10,chamfer=.058)
    shell.plate('CastEdge',(0,-.062,0),.62,.237,.068,chamfer=.052)
    shell.plate('BootRubber',(0,-.104,0),.55,.181,.047,chamfer=.036)
    shell.plate('SignalAmber',(0,-.139,0),.496,.148,.066,chamfer=.056)
    shell.made()
    guard=Part(col,'Bent lamp guard',.001)
    for x in [-.204,-.102,0,.102,.204]:
        guard.tube('BilgeSteel',[(x,-.078,-.104),(x,-.160,-.086),(x,-.191,-.047),(x,-.191,.047),(x,-.16,.086),(x,-.078,.104)],.009)
    bolts(guard,[(x,-.062,0) for x in [-.321,.321]],.022)
    guard.made()
    return col

def deck_sill():
    col=module('DeckSill')
    foot=Part(col,'Folded sole and drainage slots',.003)
    foot.plate('BilgeSteel',(0,0,.012),.235,1.0,.024,(X,Y),.036)
    for y in [-.39,-.145,.10,.345]:
        foot.plate('EnamelAtlantic',(0,y,.031),.203,.214,.025,(X,Y),.023)
        for x in [-.054,.0,.054]:
            foot.plate('BootRubber',(x,y,.047),.022,.143,.012,(X,Y),.007)
    bolts(foot,[(x,y,.029) for x in [-.086,.086] for y in [-.454,.46]],.012,d=Z)
    foot.made()
    return col

def cable_trunk():
    col=module('CableRace')
    steel=Part(col,'Perforated cable channel',.004)
    steel.plate('BilgeSteel',(0,0,0),1.59,.224,.10)
    for z in [-.112,.112]: steel.plate('EnamelAtlantic',(0,-.083,z),1.59,.027,.128)
    steel.made()
    wires=Part(col,'Harness with saddle straps',.002)
    for i,z in enumerate([-.068,-.023,.023,.068]):
        wires.pin('HandleOchre' if i==1 else 'BootRubber',(-.787,-.068,z),(.787,-.068,z),.019,8)
    for x in [-.59,0,.59]:
        wires.tube('CastEdge',[(x,-.067,-.116),(x,-.108,-.099),(x,-.132,-.069),(x,-.132,.069),(x,-.108,.099),(x,-.067,.116)],.014)
    wires.made()
    return col

def pipe_saddle():
    col=module('SplitSaddle')
    shell=Part(col,'Flanged split pipe saddle')
    shell.turn('BilgeSteel',(0,.21,0),(0,-.135,0),[(0,.282),(.15,.285),(.23,.222),(.74,.222),(.79,.287),(.97,.287),(1,.27)],16,.162)
    for x in [-.263,.263]:
        shell.plate('EnamelAtlantic',(x,-.025,0),.16,.094,.27,chamfer=.035)
        shell.pin('CastEdge',(x,-.02,.041),(x,-.02,.089),.033,6)
    shell.turn('CastEdge',(0,-.116,0),(0,-.147,0),[(0,.229),(1,.224)],16,.181)
    shell.made()
    return col

def pressure_dial():
    col=module('PressureDial')
    shell=Part(col,'Liquid filled manometer casing',.003)
    shell.turn('BilgeSteel',(0,.057,0),(0,-.058,0),[(0,.174),(.25,.194),(.62,.194),(.76,.207),(1,.207)],24,.159)
    shell.turn('CastEdge',(0,-.057,0),(0,-.075,0),[(0,.203),(1,.194)],24,.168)
    shell.pin('GaugeGlaze',(0,-.032,0),(0,-.055,0),.171,24)
    shell.made()
    scale=Part(col,'Instrument scale pointer and hub',0)
    for j in range(19):
        theta=radians(-128+j*256/18)
        rad=.119 if j%3==0 else .135
        scale.beam('IndicatorVermilion' if j>15 else 'MarkingIvory',(sin(theta)*rad,-.062,cos(theta)*rad),(sin(theta)*.154,-.062,cos(theta)*.154),.008 if j%3==0 else .005,.005)
    scale.extrude('HandleOchre',(0,-.067,0),X,Z,[(-.023,-.02),(.011,.015),(-.083,.117)],.006)
    scale.pin('CastEdge',(0,-.064,0),(0,-.076,0),.018)
    scale.made()
    return col

def vault_rib():
    col=module('VaultHaunch')
    body=Part(col,'Forged bracket web and flange')
    contour=[(-.94,.44),(.78,.44),(.93,.29),(.93,-.52),(.72,-.52),(.68,-.20),(.36,.095),(-.81,.235)]
    body.extrude('EnamelAtlantic',(0,0,0),X,Z,contour,.20)
    for y in [-.131,.131]:
        body.extrude('BilgeSteel',(0,y,0),X,Z,contour,.055)
    body.beam('CastEdge',(-.82,-.173,.30),(.38,-.173,.174),.051,.057)
    body.beam('CastEdge',(.38,-.173,.174),(.80,-.173,-.257),.051,.057)
    bolts(body,[(.79,-.164,z) for z in [-.32,-.15,.18,.29]],.033)
    body.made()
    return col

def samples():
    return [pressure_hatch(), utility_lamp(), deck_sill(), cable_trunk(), pipe_saddle(), pressure_dial(), vault_rib()]
