using System.Text.Json;

namespace Ro3Emu.Server.Rathena;

/// <summary>
/// Which rAthena character each RO3 role plays, kept across restarts in <c>&lt;DataDir&gt;/rathena/char_links.json</c>
/// (RO3 role id → rAthena char id). Each role has its own character: level, items, stats, position and looks are the
/// character's, so two roles of one account never share them. Held by char id, so a renamed role keeps its character.
/// </summary>
internal sealed class RathenaCharLinks(string dir)
{
    private readonly string _path = Path.Combine(dir, "char_links.json");
    private readonly Lock _gate = new();
    private Dictionary<long, uint>? _links;

    /// <summary>The char id the role plays, if it was linked.</summary>
    public uint? Of(long roleId)
    {
        lock (_gate) return Links().TryGetValue(roleId, out var cid) ? cid : null;
    }

    /// <summary>The char ids other roles play: never given to <paramref name="roleId"/>.</summary>
    public HashSet<uint> TakenByOthers(long roleId)
    {
        lock (_gate) return [.. Links().Where(l => l.Key != roleId).Select(l => l.Value)];
    }

    /// <summary>Links the role to the char; false when the file could not be written (the link lasts until the server stops).</summary>
    public bool Set(long roleId, uint cid)
    {
        lock (_gate)
        {
            var links = Links();
            if (links.TryGetValue(roleId, out var known) && known == cid) return true;
            links[roleId] = cid;
            try
            {
                Directory.CreateDirectory(dir);
                string tmp = _path + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(links.ToDictionary(l => l.Key.ToString(System.Globalization.CultureInfo.InvariantCulture), l => l.Value)));
                File.Move(tmp, _path, overwrite: true);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        }
    }

    private Dictionary<long, uint> Links()
    {
        if (_links != null) return _links;
        _links = [];
        try
        {
            if (File.Exists(_path))
                foreach (var (role, cid) in JsonSerializer.Deserialize<Dictionary<string, uint>>(File.ReadAllBytes(_path)) ?? [])
                    if (long.TryParse(role, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out long id))
                        _links[id] = cid;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return _links;
    }
}
