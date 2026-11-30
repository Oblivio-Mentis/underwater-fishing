from math import sin, cos, radians
from forge import *

def jaw_quadrant():
    col=module('ContainmentQuadrant')
    carrier=Part(col,'Split toroidal jaw carrier',.009)
    def segment(obj,material,angles,cross):
        vertices=[]
        for angle in angles:
            c,s=cos(radians(angle)),sin(radians(angle))
            vertices.append([(r*c,y,r*s) for r,y in cross])
        obj.rows(vertices,material)
    angles=list(range(-36,37,6))
    segment(carrier,'EnamelAtlantic',angles,[(1.81,.045),(1.91,.117),(2.22,.117),(2.31,.03),(2.30,-.055),(2.20,-.143),(1.89,-.143),(1.81,-.094)])
    segment(carrier,'BootRubber',angles,[(1.77,.04),(1.815,.066),(1.848,.039),(1.851,-.103),(1.81,-.15),(1.775,-.113)])
    carrier.made()
    dogs=Part(col,'Contact shoes split keys and locking heads',.005)
    for angle in [-25,0,25]:
        sweep=[angle-9,angle-5,angle,angle+5,angle+9]
        segment(dogs,'CastEdge',sweep,[(1.876,-.13),(1.91,-.174),(2.168,-.174),(2.213,-.135),(2.203,-.107),(1.89,-.11)])
        for da in [-6,6]:
            a=radians(angle+da);r=2.09
            dogs.pin('BilgeSteel',(r*cos(a),-.171,r*sin(a)),(r*cos(a),-.222,r*sin(a)),.046,6)
        a=radians(angle)
        r=1.947
        dogs.pin('HandleOchre',(r*cos(a),-.170,r*sin(a)),(r*cos(a),-.202,r*sin(a)),.054,8)
    dogs.made()
    return col

def wall_panel():
    col=module('PressureBay')
    panel=Part(col,'Pressed double skin bulkhead plate',.008)
    panel.plate('BilgeSteel',(0,0,0),1.38,1.22,.096,chamfer=.088)
    panel.plate('EnamelAtlantic',(0,-.057,.01),1.29,1.12,.074,chamfer=.088)
    panel.plate('EnamelAtlantic',(0,-.101,.01),1.13,.953,.038,chamfer=.121)
    for z in [-.466,.466]:
        panel.beam('CastEdge',(-.485,-.127,z),(.485,-.127,z),.018,.024)
    bolts(panel,[(x,-.10,z) for x in [-.571,.571] for z in [-.449,.449]],.024)
    panel.made()
    return col

def navhood():
    col=module('SoundingRepeater')
    shell=Part(col,'Hooded engine order repeater housing',.005)
    side=[(-.163,-.205),(.207,-.184),(.213,.174),(.086,.217),(-.187,.210),(-.212,.17),(-.16,.128),(.043,.112),(.035,-.091),(-.158,-.138)]
    for x in [-.512,.512]: shell.extrude('EnamelAtlantic',(x,0,0),Y,Z,side,.072)
    shell.plate('EnamelAtlantic',(0,.01,.177),1.08,.366,.074,(X,Y),.034)
    shell.plate('BilgeSteel',(0,.059,-.018),1.02,.333,.189,chamfer=.046)
    shell.beam('CastEdge',(-.468,-.072,-.176),(.468,-.072,-.176),.039,.05)
    shell.made()
    return col

def deck_tile():
    col=module('ServiceDeck')
    hatch=Part(col,'Pull-up service floor pan',.004)
    hatch.plate('BilgeSteel',(0,0,.017),1.24,1.56,.034,(X,Y),.075)
    hatch.plate('EnamelAtlantic',(0,0,.037),1.17,1.487,.022,(X,Y),.059)
    for x in [-.48,.48]:
        for y in [-.588,.588]:
            hatch.plate('BootRubber',(x,y,.052),.086,.149,.012,(X,Y),.025)
            hatch.pin('CastEdge',(x-.033,y,.057),(x+.033,y,.057),.009,8)
    for x in [-.35,-.312]: hatch.plate('BootRubber',(x,0,.051),.016,.827,.01,(X,Y),.004)
    hatch.made()
    return col
