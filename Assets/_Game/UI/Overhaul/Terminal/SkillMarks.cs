using UnityEngine;
using System.Collections.Generic;

namespace Raid.UI
{
    internal sealed class SkillMarks
    {
        const int Columns = 12, Rows = 13;
        readonly Texture2D sheet;
        readonly Sprite[] sprites = new Sprite[147];
        readonly Dictionary<string,int> perkSlots = new();
        public SkillMarks(Texture2D sheet, TextAsset keys) {
            this.sheet=sheet;
            if(!keys)return;
            var ordered=keys.text.Trim().Split('\n');
            for(int i=0;i<ordered.Length;i++)perkSlots[ordered[i].Trim()]=50+i;
        }
        public Sprite Perk(string key,Sprite fallback) => perkSlots.TryGetValue(key,out var slot) ? At(slot) : For(key,fallback);

        public Sprite For(string key, Sprite fallback = null)
        {
            int index = key switch
            {
                "harpoon.reel1" or "net.reel" => 0,
                "harpoon.brake" => 1,
                "harpoon.cable1" => 2,
                "harpoon.damper1" => 3,
                "harpoon.release.cooldown" or "process.speed" or "feed.timer.window" or "gosha.wait" => 4,
                "harpoon" or "harpoon.sharp1" or "harpoon.pierce" or "active" => 5,
                "harpoon.shaft1" => 6,
                "harpoon.stopper" or "harpoon.release.tension" or "net.fixed" => 7,
                "suit.armor1" or "logistics.guard1" => 8,
                "suit.air1" or "suit.aircap" or "oxygen" or "oxygen.tank1" => 9,
                "suit.seal1" => 10,
                "suit.pressure1" => 11,
                "suit.pocket1" or "suit.clipcap" or "suit.stack1" or "fins.cargo1" or "dynamite.stock1" or "vacuum.bin1" or "net.bin1" or "trap.bin1" or "mail.bin1" or "magnet.load1" => 12,
                "suit.scan" => 13,
                "suit.surge1" or "lure.power1" => 14,
                "suit.hp1" or "ship.med1" or "ship.aid1" or "oxygen.regen" => 15,
                "suit.lightrange1" or "suit.lightwidth1" or "ship.light1" => 16,
                "fins" or "fins.fins1" => 17,
                "fins.tow" or "monster.tow" => 18,
                "ship" or "ship.hull1" => 19,
                "ship.airlock1" => 20,
                "ship.deep" => 21,
                "ship.flood" => 22,
                "monster" => 49,
                "logistics.cage1" or "cage" or "monster.strength1" => 23,
                "logistics.winch1" => 24,
                "process.repair" or "logistics.loader" or "logistics" or "monster.transport" => 25,
                "logistics.return" => 26,
                "logistics.reservoir1" or "gosha.fetch" or "dynamite.catch" or "hunt" => 27,
                "gosha.signal1" or "lure.range1" => 28,
                "gosha.speed1" or "oxygen.speed1" or "mail.speed1" => 29,
                "gosha.searchRadius" or "magnet.radius1" or "dynamite.zone1" or "net.area1" => 30,
                "gosha.delivery" or "mail" => 31,
                "process.metal1" => 32,
                "process.bio1" => 33,
                "process.chitin1" => 34,
                "process.elec1" => 35,
                "process" or "process.sep1" or "suit.exp" => 36,
                "feed" or "feed.prep1" => 37,
                "charge" or "dynamite" or "dynamite.quality1" => 38,
                "vacuum" or "vacuum.suction1" => 39,
                "net" or "net.mesh1" => 40,
                "trap" or "trap.count1" or "passive" => 41,
                "lure" or "trap.bait1" or "lure.selective" or "monster.decoy" => 42,
                "magnet" => 43,
                "magnet.auto" or "lure.auto" or "trap.network" or "vacuum.industrial" or "net.industrial" or "monster.industrial" or "logistics.double" or "industry" => 44,
                "suit" or "personal" => 45,
                "gosha" => 46,
                "technology" => 47,
                "team" => 48,
                _ => -1
            };
            if (index < 0 || !sheet) return fallback;
            return At(index);
        }
        Sprite At(int index)
        {
            if (sprites[index]) return sprites[index];
            // Work in texture pixels, also when a quality setting downsamples the atlas.
            int col=index%Columns, row=Rows-1-index/Columns;
            int x=col*sheet.width/Columns, y=row*sheet.height/Rows;
            int width=(col+1)*sheet.width/Columns-x, height=(row+1)*sheet.height/Rows-y;
            var rect=new Rect(x,y,width,height);
            return sprites[index] = Sprite.Create(sheet, rect, Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect);
        }
        public void Dispose()
        {
            foreach (var sprite in sprites) if (sprite) Object.Destroy(sprite);
        }
    }
}
