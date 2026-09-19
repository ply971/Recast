using System.Collections.Generic;

namespace RealityForge.WorldModel
{
    public enum RelationType
    {
        On,
        Near,
        Left,
        Right,
        InFrontOf,
        Holding,
    }

    /// <summary>A directed relation between two entities, for example "cup On table". Evaluation logic arrives in S5-T03.</summary>
    public readonly struct RelationEdge
    {
        public readonly int SubjectId;
        public readonly RelationType Relation;
        public readonly int ObjectId;
        public readonly float Confidence;

        public RelationEdge(int subjectId, RelationType relation, int objectId, float confidence = 1f)
        {
            SubjectId = subjectId;
            Relation = relation;
            ObjectId = objectId;
            Confidence = confidence;
        }
    }

    /// <summary>
    /// Holds relation edges between entity IDs. This is only storage and lookup. Something else decides which
    /// relations are true. A subject, relation and object triple exists at most once.
    /// </summary>
    public sealed class SceneGraph
    {
        readonly List<RelationEdge> _edges = new List<RelationEdge>(32);

        public int Count => _edges.Count;

        public IReadOnlyList<RelationEdge> Edges => _edges;

        /// <summary>Adds the edge, or replaces the confidence of an existing edge with the same triple.</summary>
        public void Set(in RelationEdge edge)
        {
            var index = IndexOf(edge.SubjectId, edge.Relation, edge.ObjectId);
            if (index >= 0) _edges[index] = edge;
            else _edges.Add(edge);
        }

        public bool Remove(int subjectId, RelationType relation, int objectId)
        {
            var index = IndexOf(subjectId, relation, objectId);
            if (index < 0) return false;
            _edges.RemoveAt(index);
            return true;
        }

        /// <summary>Removes every edge that mentions the entity. Returns how many were removed.</summary>
        public int RemoveEntity(int entityId)
        {
            var removed = 0;
            for (var i = _edges.Count - 1; i >= 0; i--)
            {
                if (_edges[i].SubjectId != entityId && _edges[i].ObjectId != entityId) continue;
                _edges.RemoveAt(i);
                removed++;
            }

            return removed;
        }

        public bool TryGet(int subjectId, RelationType relation, int objectId, out RelationEdge edge)
        {
            var index = IndexOf(subjectId, relation, objectId);
            if (index < 0)
            {
                edge = default;
                return false;
            }

            edge = _edges[index];
            return true;
        }

        /// <summary>Copies the edges whose subject is the entity into the list. Allocates nothing.</summary>
        public void GetFrom(int subjectId, List<RelationEdge> results)
        {
            results.Clear();
            for (var i = 0; i < _edges.Count; i++)
                if (_edges[i].SubjectId == subjectId) results.Add(_edges[i]);
        }

        /// <summary>Copies the edges whose object is the entity into the list. Allocates nothing.</summary>
        public void GetTo(int objectId, List<RelationEdge> results)
        {
            results.Clear();
            for (var i = 0; i < _edges.Count; i++)
                if (_edges[i].ObjectId == objectId) results.Add(_edges[i]);
        }

        public void Clear() => _edges.Clear();

        int IndexOf(int subjectId, RelationType relation, int objectId)
        {
            for (var i = 0; i < _edges.Count; i++)
            {
                var e = _edges[i];
                if (e.SubjectId == subjectId && e.Relation == relation && e.ObjectId == objectId) return i;
            }

            return -1;
        }
    }
}
