using System;
using System.Diagnostics;
using nel;
using m2d;
using XX;

namespace CradleNoels.Battle;

// The host publishes completed world frames. Clients can catch up, but never simulate beyond a grant.
internal static class MatchClock
{
    internal const int Hz = 60;
    private static readonly Stopwatch elapsed = new();
    private static RoomSession session;
    private static int granted;
    private static long clientStart = -1;
    internal static int Frame { get; private set; }
    internal static bool Running => session != null;
    internal static bool Stepping { get; private set; }

    internal static void Start(RoomSession room)
    {
        session = room;
        Frame = 0;
        elapsed.Restart();
        Map2d.setTimeScale(1f);
    }

    internal static void Grant(int frame)
    {
        if (frame <= granted) return;
        granted = frame;
        if (session != null && clientStart < 0) clientStart = elapsed.ElapsedTicks - (long)(Math.Max(0, frame - 3) * (double)Stopwatch.Frequency / Hz);
    }

    internal static void Stop()
    {
        session = null;
        Frame = granted = 0;
        clientStart = -1;
        elapsed.Reset();
    }

    internal static int DueSteps(int completed, int ceiling, long elapsedTicks)
    {
        long due = Math.Min(ceiling, elapsedTicks * Hz / Stopwatch.Frequency) - completed;
        return (int)Math.Max(0L, Math.Min(6L, due));
    }

    internal static void Step(SceneGame scene)
    {
        if (!session.Room.IsHost && clientStart < 0)
        {
            if (granted == 0) return;
            clientStart = elapsed.ElapsedTicks - (long)(Math.Max(0, granted - 3) * (double)Stopwatch.Frequency / Hz);
        }
        bool host = session.Room.IsHost;
        int ceiling = session.Sealed ? session.ResultFrame : host ? int.MaxValue : granted;
        int count = DueSteps(Frame, ceiling, elapsed.ElapsedTicks - (host ? 0 : clientStart));
        int oldAf = X.AF, oldEf = X.AF_EF;
        Stepping = true;
        try
        {
            X.AF = X.AF_EF = 1;
            for (int i = 0; i < count && session != null && !MatchFlow.Settled && (!session.Sealed || Frame < session.ResultFrame); i++)
            {
                if (i > 0) IN.clearPushDown();
                Frame++;
                if (!host && MatchFlow.Fighting && ShadowNoels.LocalPlayer is PRNoel player)
                    EnemySync.PlayBossFrame(player);
                scene.runIRD(1f);
                scene.FixedUpdate();
                MatchFlow.AfterWorldFrame();
                if (session != null && session.Room.IsHost && Frame % 3 == 0)
                    session.PublishClock(Frame);
            }
        }
        finally
        {
            X.AF = oldAf;
            X.AF_EF = oldEf;
            Stepping = false;
        }
    }
}
