using System;
using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;

namespace SprocketConnector.Setup
{
    /// <summary>The setup groups on the server: which connectors of each construct share which setup.</summary>
    /// <remarks>
    ///     A group's lists are kept in one connector of it, its hero, as Sprocket keeps a program in one programmable block; the
    ///     others keep only the group's name. Sorted again on the tick after a connector comes or goes, changes group, or the
    ///     game regroups the grids of a construct holding one: a group lost its hero takes another; a construct split leaves each
    ///     part a copy of each group with connectors on it; two constructs joined keep their groups, one of each name, where two
    ///     of a name hold the same lists, and the smaller construct's otherwise renamed after that construct, numbered on a clash.
    /// </remarks>
    public sealed class SetupGroups
    {
        readonly HashSet<ConnectorBlock> _connectors = new HashSet<ConnectorBlock>();
        readonly Dictionary<IMyGridGroupData, Dictionary<string, List<ConnectorBlock>>> _buckets = new Dictionary<IMyGridGroupData, Dictionary<string, List<ConnectorBlock>>>();
        readonly HashSet<IMyGridGroupData> _watched = new HashSet<IMyGridGroupData>();
        readonly HashSet<IMyGridGroupData> _seen = new HashSet<IMyGridGroupData>();
        readonly List<IMyGridGroupData> _unwatched = new List<IMyGridGroupData>();
        readonly Dictionary<SetupGroup, List<ConnectorBlock>> _homes = new Dictionary<SetupGroup, List<ConnectorBlock>>();
        readonly HashSet<SetupGroup> _claimed = new HashSet<SetupGroup>();
        readonly List<SetupGroup> _olds = new List<SetupGroup>();
        readonly List<IMyCubeGrid> _grids = new List<IMyCubeGrid>();
        readonly Action<IMyGridGroupData, IMyCubeGrid, IMyGridGroupData> _regrouped;
        readonly Action<IMyGridGroupData> _released;
        bool _isDirty;

        // How many times a sorting goes over the connectors again for those it renamed, at most.
        const int MostPasses = 4;

        /// <summary>Initializes the groups, with no connectors yet.</summary>
        public SetupGroups()
        {
            _regrouped = (group, grid, other) => _isDirty = true;
            _released = group =>
            {
                Unwatch(group);
                _isDirty = true;
            };
        }

        /// <summary>Raised after a sorting for each connector whose group or lists changed, so work planned from them is planned again.</summary>
        public event Action<ConnectorBlock> Changed;

        /// <summary>Takes <paramref name="connector" />, its storage read, into its construct's group of its name, as of the next tick.</summary>
        public void Add(ConnectorBlock connector)
        {
            if (_connectors.Add(connector))
                _isDirty = true;
        }

        /// <summary>Lets go of <paramref name="connector" />, closing; its group takes another hero on the next tick.</summary>
        public void Remove(ConnectorBlock connector)
        {
            if (!_connectors.Remove(connector))
                return;
            var group = connector.Group;
            connector.Group = null;
            if (group == null)
                return;
            group.Members.Remove(connector);
            if (group.Hero == connector)
                group.Hero = group.Members.Count > 0 ? group.Members[0] : null;
            _isDirty = true;
        }

        /// <summary>Moves <paramref name="connector" /> into its construct's group named <paramref name="name" />, made with a copy of <paramref name="lists" /> where there is none.</summary>
        /// <returns>The group it is in now.</returns>
        public SetupGroup Move(ConnectorBlock connector, string name, ConnectorSetup lists)
        {
            Sort();
            name = GroupNames.Clean(name);
            var old = connector.Group;
            if (old != null && GroupNames.AreSame(old.Name, name))
                return old;
            var construct = ConstructOf(connector);
            var target = Find(construct, name);
            if (target == null)
            {
                var setup = new ConnectorSetup();
                setup.Load(lists.ToStored());
                target = new SetupGroup(name, setup, true) { Construct = construct, Hero = connector };
            }

            if (old != null)
            {
                old.Members.Remove(connector);
                if (old.Hero == connector)
                    old.Hero = old.Members.Count > 0 ? old.Members[0] : null;
            }

            connector.GroupName = target.Name;
            connector.Group = target;
            target.Members.Add(connector);
            if (target.Hero == null)
                target.Hero = connector;
            Changed?.Invoke(connector);
            return target;
        }

        /// <summary>Returns the groups of <paramref name="connector" />'s construct, sorted as of now.</summary>
        public void GroupsBeside(ConnectorBlock connector, List<SetupGroup> groups)
        {
            Sort();
            groups.Clear();
            var construct = ConstructOf(connector);
            foreach (var other in _connectors)
            {
                var group = other.Group;
                if (group != null && group.Construct == construct && !groups.Contains(group))
                    groups.Add(group);
            }
        }

        /// <summary>Sorts the connectors into groups where anything changed since the last sorting; call every tick.</summary>
        public void Update() => Sort();

        /// <summary>Lets go of every group and what it watches.</summary>
        public void Close()
        {
            foreach (var group in _watched)
            {
                group.OnGridAdded -= _regrouped;
                group.OnGridRemoved -= _regrouped;
                group.OnReleased -= _released;
            }

            _watched.Clear();
            foreach (var connector in _connectors)
                connector.Group = null;
            _connectors.Clear();
        }

        /// <summary>Returns the group named <paramref name="name" /> on <paramref name="connector" />'s construct, sorted as of now, or null where there is none.</summary>
        public SetupGroup Find(ConnectorBlock connector, string name)
        {
            Sort();
            return Find(ConstructOf(connector), name);
        }

        SetupGroup Find(IMyGridGroupData construct, string name)
        {
            foreach (var connector in _connectors)
            {
                var group = connector.Group;
                if (group != null && group.Construct == construct && GroupNames.AreSame(group.Name, name))
                    return group;
            }

            return null;
        }

        static IMyGridGroupData ConstructOf(ConnectorBlock connector) => MyAPIGateway.GridGroups.GetGridGroup(GridLinkTypeEnum.Mechanical, connector.Block.CubeGrid);

        void Sort()
        {
            if (!_isDirty)
                return;
            _isDirty = false;
            for (var pass = 0; pass < MostPasses && SortOnce(); pass++)
            {
            }

            WatchConstructs();
        }

        // One sorting; returns true if it renamed any connector's group, which the next pass sorts again.
        bool SortOnce()
        {
            _buckets.Clear();
            foreach (var connector in _connectors)
            {
                if (connector.Block.MarkedForClose)
                    continue;
                var construct = ConstructOf(connector);
                if (construct == null)
                    continue;
                Dictionary<string, List<ConnectorBlock>> names;
                if (!_buckets.TryGetValue(construct, out names))
                    _buckets[construct] = names = new Dictionary<string, List<ConnectorBlock>>();
                var key = GroupNames.KeyOf(connector.GroupName);
                List<ConnectorBlock> members;
                if (!names.TryGetValue(key, out members))
                    names[key] = members = new List<ConnectorBlock>();
                members.Add(connector);
            }

            // Each group as it was stays with the members holding its hero, or its first member where the hero is gone: a split
            // leaves the other part a copy.
            _homes.Clear();
            foreach (var names in _buckets.Values)
            {
                foreach (var members in names.Values)
                {
                    foreach (var member in members)
                    {
                        var group = member.Group;
                        if (group == null)
                            continue;
                        List<ConnectorBlock> home;
                        if (!_homes.TryGetValue(group, out home) || group.Hero == member)
                            _homes[group] = members;
                    }
                }
            }

            _claimed.Clear();
            var isRenamed = false;
            foreach (var construct in _buckets)
            {
                var info = Describe(construct.Key);
                foreach (var bucket in construct.Value)
                    isRenamed |= Settle(construct.Key, construct.Value, bucket.Value, info);
            }

            return isRenamed;
        }

        // Settles the members of one construct's name: the group they keep, the groups joined into it, those renamed, and their
        // hero. Returns true if any member was renamed.
        bool Settle(IMyGridGroupData construct, Dictionary<string, List<ConnectorBlock>> names, List<ConnectorBlock> members, KeyValuePair<string, int> info)
        {
            _olds.Clear();
            foreach (var member in members)
            {
                var group = member.Group;
                if (group != null && !_olds.Contains(group))
                    _olds.Add(group);
            }

            // The group this construct had the longest, the larger construct's before a join, is kept; those of this name that came
            // with a construct joined to it join it where their lists are the same, and are renamed after that construct otherwise.
            _olds.Sort((a, b) => b.ConstructBlocks.CompareTo(a.ConstructBlocks));
            SetupGroup kept = null;
            var isRenamed = false;
            foreach (var old in _olds)
            {
                List<ConnectorBlock> home;
                var isHome = _homes.TryGetValue(old, out home) && home == members && !_claimed.Contains(old);
                if (kept == null)
                {
                    kept = isHome ? old : Copy(old);
                    _claimed.Add(kept);
                    continue;
                }

                if (!isHome || old.Setup.HasSameLists(kept.Setup) || !old.HasLists)
                    continue;
                // Came with a construct joined to this one, under the same name, with lists of its own: renamed after the construct
                // it came with, so neither construct's lists are lost.
                var name = Unique(names, old.ConstructName ?? old.Name);
                foreach (var member in members)
                {
                    if (member.Group == old)
                        member.GroupName = name;
                }

                old.Name = name;
                _claimed.Add(old);
                isRenamed = true;
            }

            if (kept == null)
                kept = new SetupGroup(GroupNames.Clean(members[0].GroupName), new ConnectorSetup(), false);

            // A connector not sorted before, holding lists of its own, read from a save or set before its first sorting, gives a group
            // made empty its lists.
            if (!kept.HasLists)
            {
                foreach (var member in members)
                {
                    if (member.Group != null || member.OwnLists.IsEmpty)
                        continue;
                    kept.Setup.Load(member.OwnLists.ToStored());
                    kept.HasLists = true;
                    kept.Hero = member;
                    break;
                }
            }

            kept.Construct = construct;
            kept.ConstructName = info.Key;
            kept.ConstructBlocks = info.Value;
            kept.Members.Clear();
            foreach (var member in members)
            {
                if (member.Group != null && member.Group != kept && !GroupNames.AreSame(member.GroupName, kept.Name))
                    continue;
                var isMoved = member.Group != kept;
                member.Group = kept;
                member.GroupName = kept.Name;
                kept.Members.Add(member);
                if (isMoved)
                    Changed?.Invoke(member);
            }

            if (kept.Hero == null || !kept.Members.Contains(kept.Hero))
                kept.Hero = kept.Members.Count > 0 ? kept.Members[0] : null;
            return isRenamed;
        }

        static SetupGroup Copy(SetupGroup group)
        {
            var setup = new ConnectorSetup();
            setup.Load(group.Setup.ToStored());
            return new SetupGroup(group.Name, setup, group.HasLists) { ConstructName = group.ConstructName, ConstructBlocks = group.ConstructBlocks };
        }

        // A name no group of the construct has: the name itself, or numbered from 2.
        static string Unique(Dictionary<string, List<ConnectorBlock>> names, string name)
        {
            name = GroupNames.Clean(name);
            if (!names.ContainsKey(GroupNames.KeyOf(name)))
                return name;
            for (var number = 2; ; number++)
            {
                var numbered = GroupNames.Clean(name + " (" + number + ")");
                if (!names.ContainsKey(GroupNames.KeyOf(numbered)))
                    return numbered;
            }
        }

        // The construct's name, its largest grid's, as Sprocket and the docked construct name have it, and its block count.
        KeyValuePair<string, int> Describe(IMyGridGroupData construct)
        {
            _grids.Clear();
            construct.GetGrids(_grids);
            string name = null;
            var largest = -1;
            var blocks = 0;
            foreach (var grid in _grids)
            {
                var count = (grid as MyCubeGrid)?.BlocksCount ?? 0;
                blocks += count;
                if (count <= largest)
                    continue;
                largest = count;
                name = grid.CustomName;
            }

            _grids.Clear();
            return new KeyValuePair<string, int>(name, blocks);
        }

        // Watches the grid groups of the constructs holding connectors, for joins and splits, and lets go of the rest.
        void WatchConstructs()
        {
            _seen.Clear();
            foreach (var construct in _buckets.Keys)
            {
                _seen.Add(construct);
                if (!_watched.Add(construct))
                    continue;
                construct.OnGridAdded += _regrouped;
                construct.OnGridRemoved += _regrouped;
                construct.OnReleased += _released;
            }

            _unwatched.Clear();
            foreach (var construct in _watched)
            {
                if (!_seen.Contains(construct))
                    _unwatched.Add(construct);
            }

            foreach (var construct in _unwatched)
                Unwatch(construct);
            _unwatched.Clear();
            _seen.Clear();
        }

        void Unwatch(IMyGridGroupData construct)
        {
            if (!_watched.Remove(construct))
                return;
            construct.OnGridAdded -= _regrouped;
            construct.OnGridRemoved -= _regrouped;
            construct.OnReleased -= _released;
        }
    }
}
