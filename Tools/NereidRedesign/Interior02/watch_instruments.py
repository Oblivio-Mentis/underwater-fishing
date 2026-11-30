"""Machined scale, insulated seat grips and workshop pressure-line diagnostic reels."""
from math import sin, cos, radians
from forge import *

def seat_cap(col):
    rear=Part(col,'Seat back anti-slip handholds and spine',.007)
    rear.extrude('EnamelAtlantic',(0,.304,.964),X,Z,[(-.164,-.208),(.164,-.208),(.213,.118),(.16,.207),(-.16,.207),(-.213,.118)],.039)
    rear.plate('LampBone',(0,.331,1.101),.33,.089,.032,chamfer=.027)
    for x in [-.212,.212]:
        rear.tube('CastEdge',[(x,.239,.83),(x*1.19,.257,.880),(x*1.21,.284,1.079),(x,.300,1.147)],.022)
        rear.pin('HandleOchre',(x*1.19,.257,.88),(x*1.21,.284,1.079),.033,10)
    rear.plate('BootRubber',(0,.236,1.216),.46,.129,.108,chamfer=.043)
    rear.pin('CastEdge',(-.139,.27,1.15),(-.139,.27,1.215),.018,8)
    rear.pin('CastEdge',(.139,.27,1.15),(.139,.27,1.215),.018,8)
    rear.made()

def trace_recorder():
    col=module('BenchLoadRecorder')
    panel=Part(col,'Twin bobbin inspection carriage',.007)
    contour=[(-.84,-.34),(.67,-.34),(.84,-.20),(.84,.24),(.68,.34),(-.73,.34),(-.84,.22)]
    panel.extrude('EnamelAtlantic',(0,0,0),X,Z,contour,.18)
    panel.plate('LampBone',(-.18,-.108,0),1.17,.536,.072,chamfer=.065)
    panel.plate('BilgeSteel',(-.18,-.155,.03),1.07,.408,.056,chamfer=.064)
    panel.plate('BootRubber',(.584,-.109,0),.333,.525,.089,chamfer=.04)
    for z in [-.168,0,.168]:
        panel.plate('MarkingIvory',(.572,-.164,z),.170,.038,.016,chamfer=.004)
        panel.pin('CastEdge',(.678,-.158,z),(.678,-.184,z),.018,8)
    panel.made()
    reel=Part(col,'Tension spindles witness tape and proof weights',.0025)
    for x in [-.397,.077]:
        reel.turn('HandleOchre',(x,-.161,.018),(x,-.272,.018),[(0,.142),(.18,.168),(.31,.166),(.34,.108),(.76,.108),(.80,.161),(.93,.166),(1,.15)],16,.035)
        reel.turn('CastEdge',(x,-.267,.018),(x,-.295,.018),[(0,.083),(.57,.086),(1,.055)],10)
        for theta in [0,120,240]:
            a=radians(theta)
            reel.pin('BilgeSteel',(x+.121*cos(a),-.268,.018+.121*sin(a)),(x+.121*cos(a),-.274,.018+.121*sin(a)),.023,10)
    reel.tube('MarkingIvory',[(-.40,-.205,-.108),(-.25,-.205,-.137),(-.13,-.205,-.138),(.08,-.205,-.096)],.011)
    reel.beam('CastEdge',(-.69,-.176,-.22),(.35,-.176,-.22),.021,.020)
    reel.made()
    return col

def azimuth():
    col=module('CourseRepeater')
    skin=Part(col,'Gimballed binnacle and glare brow',.007)
    skin.plate('BilgeSteel',(0,0,0),1.05,.58,.20,chamfer=.105)
    skin.plate('EnamelAtlantic',(0,-.115,0),.96,.50,.097,chamfer=.095)
    skin.frame('CastEdge',(0,-.174,.005),.865,.399,.756,.30,.043,chamfer=.066)
    skin.plate('GaugeGlaze',(0,-.167,0),.781,.333,.028,chamfer=.050)
    skin.plate('BilgeSteel',(0,-.095,.263),1.038,.341,.042,(X,Y),.064)
    for x in [-.444,.444]: skin.pin('LampBone',(x,-.167,-.134),(x,-.191,-.134),.022,8)
    skin.made()
    compass=Part(col,'Etched azimuth rose and ship lubber line',.001)
    for i in range(-8,9):
        x=i*.039
        z=.097-.22*x*x
        compass.beam('MarkingIvory',(x,-.189,z),(x,-.189,z-(.061 if i%2==0 else .032)),.008,.005)
    for i in [-1,0,1]:
        x=i*.234
        compass.beam('SignalIce',(x-.04,-.190,-.057),(x+.04,-.190,-.057),.011,.007)
    compass.extrude('HandleOchre',(0,-.201,0),X,Z,[(-.028,-.109),(.028,-.109),(.006,.128),(-.006,.128)],.009)
    compass.made()
    return col
