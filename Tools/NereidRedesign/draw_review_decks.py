from pathlib import Path
import os
root=Path(__file__).resolve().parents[2]
doc=root/'Docs/ArtDirection/Nereid-Redesign-01/Revision-02'
from PIL import Image,ImageDraw,ImageFont
from math import atan2,sin,cos,pi
doc.mkdir(exist_ok=True)
W,H=1960,1080
image=Image.new('RGB',(W,H),'#f4f2e8');draw=ImageDraw.Draw(image)
ink='#20373e';thin='#687d7c';sea='#177a83';gold='#995919'
def font(size,bold=False):
 return ImageFont.truetype(str(Path(os.environ.get('WINDIR','C:/Windows'))/'Fonts')+'/'+('segoeuib.ttf' if bold else 'segoeui.ttf'),size)
def text(pos,msg,size=22,color=ink,bold=False,anchor='la'):
 draw.text(pos,msg,fill=color,font=font(size,bold),anchor=anchor)
def rect(box,fill,outline=None,w=1,rad=0):draw.rounded_rectangle(box,radius=rad,fill=fill,outline=outline,width=w)
def path(pts,c,w):draw.line(pts,fill=c,width=w,joint='curve')
def arrow(a,b,c):
 th=atan2(b[1]-a[1],b[0]-a[0]);draw.polygon([b,(b[0]-14*cos(th-.48),b[1]-14*sin(th-.48)),(b[0]-14*cos(th+.48),b[1]-14*sin(th+.48))],fill=c)
def margin(x,y,name,d):text((x,y),name,32,ink,True);text((x,y+48),d,20,thin)
def shape(poly,fill):draw.polygon(poly,fill=fill);path(poly+[poly[0]],'#465a5c',3)
text((66,47),'NEREID',58,ink,True);text((333,68),'СХЕМА ПАЛУБ',32,ink);text((1880,76),'ПРОМЫСЛОВАЯ ЭКСПЕДИЦИЯ    /    РЕД. 02',19,thin,True,'ra')
path([(64,147),(1896,147)],'#495e60',3)
margin(66,181,'Главная палуба','Вид сверху. Нос слева, правый борт сверху.')
margin(1400,181,'Ходовой мостик','Верхняя палуба над кормой.')
path([(1360,186),(1360,875)],'#c6ccbf',2)
def loc(x,z):return (int(154+(8.3-z)*30.8),int(613-x*29.0))
def shp(coords,color):shape([loc(x,z) for x,z in coords],color)
def area(x0,z0,x1,z1,c):
 shp([(x0,z0),(x0,z1),(x1,z1),(x1,z0)],c)
shp([(-2.1,9),(-4.9,7),(-6.2,-4.8),(-5.5,-18.5),(-4.4,-23.5),(-2,-25.0),(2,-25.0),(4.5,-23.5),(5.5,-18.5),(6.2,-4.8),(4.9,7),(2.1,9)],'#c9d0c7')
shp([(-1,8),(-4.2,6.6),(-5,-3.9),(-4.6,-7.3),(4.7,-7.3),(5.1,-3.8),(4.2,6.6),(1,8)],'#ebeadc')
area(1.15,-7.8,4.9,-13.5,'#e0e7dc')
area(-5.1,-7.8,-1.05,-13.6,'#d4e3df')
area(-4.6,-15.5,4.7,-22.4,'#e0e5dd')
area(-.88,-7.3,.96,-16.0,'#f9f7eb')
area(.9,-13.6,5.7,-15.3,'#f9f7eb')
shp([(5.2,-12.5),(9.9,-12.5),(11,-13.15),(11,-15.0),(9.8,-15.65),(5.2,-15.65)],'#c7dfe0')
area(-2.4,1.6,2.6,-4.5,'#afd2d1');rect((loc(0,2)[0]-12,loc(0,2)[1]-41,loc(0,2)[0]+5,loc(0,2)[1]+40),'#a56a59',rad=5)
for xc in (-4.2,-3.72,-2.65,-2.18):area(xc,-8.4,xc+.14,-11.5,'#7a9494')
# Companion berth and stairs.
area(3.5,3.6,4.8,1.8,'#e1c7a3')
for z in [-20,-20.32,-20.64,-20.96,-21.28,-21.60]:
 a=loc(-4.1,z);b=loc(-2.45,z);path([a,b],thin,3)
# Route starts at equipment, retraces the central gallery to the transverse transfer, then exits.
points=[loc(.45,-18.5),loc(.45,-14.38),loc(5.2,-14.38),loc(7.5,-14.38),loc(10.8,-14.38),loc(11.9,-14.38)]
path(points,sea,6)
for j in (1,3,5):arrow(points[j-1],points[j],sea)
for x in (6.04,10.28):
 center=loc(x,-14.25);path([(center[0]-29,center[1]),(center[0]+30,center[1])],gold,5)
for coords,title in [((0,5.45),'Главный'),((-.88,5.45),'зал'),((-.88,-.8),'Резервуар'),((3.4,-10.75),'Мастерская'),((-3.33,-12.50),'Разделка'),((-.8,-18.92),'Снаряжение')]:
 text(loc(*coords),title,18,ink,True,'mm')
def call(coords, elbow, end, label, side='la'):
 a=loc(*coords);path([a,elbow,end],thin,2);draw.ellipse((a[0]-4,a[1]-4,a[0]+4,a[1]+4),fill=thin);text((end[0],end[1]-26),label,18,ink,False,side)
call((4.18,2.75),(320,375),(165,375),'Ниша Гоши')
call((0,2.12),(139,776),(73,776),'Пасть')
call((3.76,-.8),(487,371),(590,371),'Пост распределения')
call((7.72,-13.2),(875,326),(1037,326),'Шлюз и пост насоса')
call((-3.35,-20.48),(1080,797),(1210,797),'Трап на мостик')
text((867,273),'В ОКЕАН',18,sea,True)
text((124,846),'НОС',17,thin,True);text((1192,846),'КОРМА',17,thin,True,'ra')
# Upper deck: curved panoramic windows, integrated helm and lower landing.
shape([(1450,437),(1507,379),(1781,379),(1841,427),(1841,554),(1792,619),(1500,619),(1450,568)],'#dde6dd')
path([(1463,450),(1512,400),(1775,400),(1829,440)],sea,8)
rect((1540,433,1752,468),'#9bb2ac',ink,2,7)
text((1647,518),'Рубка',29,ink,True,'mm')
for x in (1565,1700):rect((x,475,x+29,491),'#677d78',rad=4)
for j in range(6):path([(1477+j*9,558),(1477+j*9,592)],thin,3)
text((1400,685),'Панорамное остекление и пост глубины',20)
text((1400,724),'Трап ведёт в отсек снаряжения.',20,thin)
path([(65,895),(1896,895)],thin,2)
path([(70,946),(148,946)],sea,6);arrow((70,946),(148,946),sea);text((171,929),'Путь экипажа',23,ink,True)
path([(70,990),(146,990)],gold,5);text((171,974),'Гермозатвор',21)
text((497,927),'Из снаряжения в шлюз',24,ink,True);text((497,971),'Вернитесь в осевой коридор и поверните на правый борт в поперечный проход.',22)
text((1888,1021),'СХЕМА ПРОХОДОВ   /   БЕЗ МАСШТАБА',15,thin,True,'ra')
image.save(doc/'План-палуб.png',optimize=True)
