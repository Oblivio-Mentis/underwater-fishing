"""Blender: -b --python watchlight.py -- --build --publish, or --inspect."""
import sys
sys.dont_write_bytecode=True
from pathlib import Path
HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(HERE.parent/"Mill02"))
import source
from forms import *


def sill():
    out=[];housing=part(out,"Recessed waylight shoe","Shell")
    panel(housing,[(-.395,-.081),(-.420,-.026),(-.379,.093),(-.248,.127),(.302,.118),(.405,.056),(.418,-.037),(.358,-.086)],
          "Z",-.016,.076,"frame","blue")
    panel(housing,[(-.318,-.041),(-.343,.023),(-.302,.075),(.298,.075),(.335,.043),(.310,-.041)],
          "Z",.063,.022,"iron","frame")
    for x in [-.36,.36]:tube(housing,(x,.023,.070),(x,.023,.081),.018,"alloy",sides=6)
    lens=part(out,"Three prismatic route lenses","Optics")
    for x in [-.186,0,.186]:
        panel(lens,[(x-.069,-.016),(x-.047,.046),(x+.068,.046),(x+.047,-.017)],"Z",.085,.013,"signal","signal")
    return out


def cove():
    out=[];case=part(out,"Oblique luminaire hood and return flange","Shell")
    for x in [-.305,.305]:
        panel(case,[(-.012,-.105),(-.015,.135),(.114,.146),(.201,.064),(.248,-.112),(.189,-.145)],
              "X",x,.042 if x>0 else -.042,"blue","iron")
    body(case,(0,.089,.084),(.627,.088,.227),"blue")
    body(case,(0,-.023,.041),(.649,.224,.081),"frame")
    case.beam((-.325,-.117,.194),(.325,-.117,.194),.041,.055,"iron")
    for x in [-.237,.237]:
        tube(case,(x,.060,.01),(x,.060,-.04),.032,"iron",sides=6)
    glass=part(out,"Milk glass and safety bars","Optics")
    for i in range(5):
        x=(i-2)*.114
        glass.face("warm",[(x-.052,.057,.099),(x+.052,.057,.099),(x+.052,-.106,.171),(x-.052,-.106,.171)],(0,-.3,1))
        glass.beam((x-.056,.055,.101),(x-.056,-.109,.175),.014,.017,"iron")
    return out


source.PAINT={k:v for k,v in source.PAINT.items() if k in ("blue","frame","iron","alloy","warm")}
source.PAINT["signal"]=("Deck route light",(.45,.76,.73))
source.MODELS={"Recessed watchlight":sill,"Caged passage luminaire":cove}
source.DEST=source.unity.ROOT/"Assets/_Game/Nereid/Redesign/Revision02/ShipAtmosphere"
source.SOURCE=HERE/"Deck safety lights.blend"
if "--build" in sys.argv:source.build()
if "--publish" in sys.argv or "--inspect" in sys.argv:source.sync("--publish" in sys.argv)
