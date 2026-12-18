using System.Linq;
using Content.Shared.Clothing;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;

// ReSharper disable once CheckNamespace
namespace Content.Client._Starfall.UserInterface.Lobby.Loadouts;

public sealed partial class StarfallLoadoutEditor
{
    private void InitializeMoff()
    {
        MoffOptions.ShowUnavailableToggled += RefreshCatalog;
        MoffOptions.RoleNameChanged += OnMoffRoleNameChanged;
    }

    /// Antags with a role loadout get a scope after the jobs, which the Special Roles tab's loadout buttons open.
    private void AddMoffAntagScopes()
    {
        var antags = _prototypeManager.EnumeratePrototypes<AntagPrototype>()
            .OrderBy(antag => Loc.GetString(antag.Name));

        foreach (var antag in antags)
        {
            var roleId = LoadoutSystem.GetJobPrototype(antag.ID);
            if (!_prototypeManager.HasIndex<RoleLoadoutPrototype>(roleId))
                continue;

            _scopes.Add(new LoadoutScope(Loc.GetString(antag.Name), roleId, null));
        }
    }

    private void OnMoffRoleNameChanged(string name)
    {
        if (_profile == null || _selectedLoadout == null)
            return;

        _selectedLoadout.EntityName = name;
        _profile = _profile.WithLoadout(_selectedLoadout);
        ProfileChanged?.Invoke(_profile);
    }
}
