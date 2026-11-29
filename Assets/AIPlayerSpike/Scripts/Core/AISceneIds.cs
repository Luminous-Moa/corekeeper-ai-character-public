// Scene ids of a game run (scene replay S0 code review F5). A scene id is "<agent>-<request number>-<play>"; the
// request number starts again at 1 when the world is entered again (the agent's State is new), so the play part is new
// for every play: a world entered (or entered again) after a Close, or another world. A play also forgets the agents'
// last scene ids, so the first "next" / "restart" / "answer" of a new play does not point into the play before.
// AISceneLog holds one and calls it under its lock.
using System;
using System.Collections.Generic;
using System.Globalization;

public sealed class AISceneIds
{
    readonly Dictionary<string, string> _last = new Dictionary<string, string>(StringComparer.Ordinal);
    int _plays;
    string _world;
    bool _renew = true;

    /// <summary>"yyyyMMdd-HHmmss-p<n>": the time the play started and its number in this game run (unique in a run).</summary>
    public string Session { get; private set; }

    /// <summary>The play ended (leaving the world, recording off): the next scene starts a new play, and events from now
    /// until that scene point at no scene (re-check N1: not at the last scene of the play that ended).</summary>
    public void EndPlay() { _renew = true; _last.Clear(); }

    /// <summary>Before a scene of world: a new play when the last one ended or the world changed.</summary>
    public void Before(string world, DateTime now)
    {
        if (!_renew && Session != null && world == _world) return;
        _renew = false;
        _world = world;
        Session = now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-p" + (++_plays).ToString(CultureInfo.InvariantCulture);
        _last.Clear();
    }

    public string Id(string agent, long req) => agent + "-" + req.ToString(CultureInfo.InvariantCulture) + "-" + Session;

    /// <summary>The agent's last scene id in this play ("" if none).</summary>
    public string Last(string agent) => agent != null && _last.TryGetValue(agent, out var id) ? id : "";

    public void SetLast(string agent, string id) { if (agent != null) _last[agent] = id; }
}
