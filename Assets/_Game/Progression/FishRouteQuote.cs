using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
namespace Raid
{
    // A confirmation identifies the exact fish and their real yields, not just a count.
    public static class FishRouteQuote
    {
        public static long Compute(IEnumerable<CatchItem> stock,int requiredFood) =>
            HashStock(stock.Where(x=>x.offering>0),requiredFood,false);

        public static bool IsDraft(CatchItem item,CatchDestination? destination=null) =>
            item != null && !item.IsSalvage && !item.dispatchCommitted && item.destination!=CatchDestination.Hold &&
            (!destination.HasValue || item.destination==CatchDestination.Selected || item.destination==destination.Value);

        public static long ComputeDraft(IEnumerable<CatchItem> stock,CatchDestination? destination=null)
        {
            var selected=stock.Where(item=>IsDraft(item,destination)).ToArray();
            return selected.Length==0?0:HashStock(selected,-1,true);
        }

        public static long ComputeSelection(IEnumerable<CatchItem> stock,CatchDestination destination,int revision = 0)
        {
            var selected=stock.Where(item=>!item.IsSalvage&&!item.dispatchCommitted).ToArray();
            return selected.Length==0?0:HashStock(selected,(int)destination+1,true,revision);
        }

        static long HashStock(IEnumerable<CatchItem> stock,int requiredFood,bool includeDestination,int? revision=null)
        {
            using(var bytes=new MemoryStream())
            {
                using(var writer=new BinaryWriter(bytes,System.Text.Encoding.UTF8,true))
                {
                    writer.Write(requiredFood);
                    if (revision.HasValue) writer.Write(revision.Value);
                    foreach(var fish in stock.OrderBy(x=>x.id))
                    {
                        writer.Write(fish.id);writer.Write(fish.biomass);writer.Write(fish.chitin);
                        writer.Write(fish.offering);writer.Write(fish.scrap);writer.Write(fish.electronics);
                        writer.Write(fish.cargoSize);writer.Write(fish.depthTier);
                        if(includeDestination)writer.Write((byte)fish.destination);
                    }
                }
                using(var sha=SHA256.Create())
                {
                    long hash=System.BitConverter.ToInt64(sha.ComputeHash(bytes.ToArray()),0)&long.MaxValue;
                    return hash==0?1:hash;
                }
            }
        }
    }
}
