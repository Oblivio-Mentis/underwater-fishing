using System.Text;
using UnityEngine;

namespace Raid.UI
{
    internal static class ProcessingReadout
    {
        internal static int Occupied(RaidWorld world)
        {
            int occupied = 0;
            for (int i = 0; i < world.View.WorkingProcessorLanes; i++)
                if (world.ProcessorLane(i).stage != ProcessorStage.Idle) occupied++;
            return occupied;
        }

        internal static string Summary(RaidWorld world)
        {
            int lanes = world.View.WorkingProcessorLanes;
            return $"В очереди: {world.ProcessingQueueCount}     Исправно: {lanes}/4     Занято: {Occupied(world)}/{lanes}";
        }

        internal static string Lanes(RaidWorld world, bool columns)
        {
            var text = new StringBuilder();
            var view = world.View;
            for (int i = 0; i < view.WorkingProcessorLanes; i++)
            {
                if (i > 0) text.Append(columns && i % 2 == 1 ? "<pos=52%>" : "\n");
                var lane = world.ProcessorLane(i);
                text.Append("№").Append(i + 1).Append("   ");
                if (lane.stage == ProcessorStage.Idle)
                {
                    text.Append("Свободна");
                    continue;
                }
                var item = view.tank.Find(fish => fish.id == lane.fishId);
                text.Append(ReelReadout.Species(item?.species)).Append(" · ");
                if (lane.stage == ProcessorStage.Ready)
                {
                    bool blocked = item != null && !view.CanCreditProcessedCatch(item, world.progression);
                    text.Append(blocked ? "Казна заполнена" : "Ожидает зачисления");
                    continue;
                }
                bool transport = lane.stage == ProcessorStage.Transport;
                float duration = transport ? FishFlow.DeliverySeconds : view.ProcessingSeconds;
                int seconds = Mathf.CeilToInt((1 - Mathf.Clamp01(lane.progress)) * duration);
                text.Append(transport ? "Подача " : "Разделка ").Append(seconds).Append(" с");
            }
            return text.ToString();
        }
    }
}
