using System.Linq;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;

public partial class HolonRepository
{
    private sealed partial class CqlSqlTranslator
    {
        internal bool HasTraversal { get; private set; }
        internal bool HasRelationship { get; private set; }

        private static string MembershipObservationSql(CqlSqlTranslator parent)
        {
            var payload = parent.CanonicalColumn("PersistentValueJson");
            var manifest = "json_extract(" + payload + ",'$.ChildRoleManifestJson')";
            return "(CASE WHEN " + payload + " IS NOT NULL AND NOT json_valid(" + payload + ") THEN "
                + SqliteCqlTraversalGuard.FunctionName + "(3) WHEN " + manifest + " IS NULL THEN 1 WHEN "
                + SqliteCqlTraversalGuard.ValidationFunctionName + "(" + manifest + "," + parent.CanonicalColumn("Id") + ")=0 THEN 0 ELSE 1 END)";
        }

        private static string MembershipSql(CqlSqlTranslator parent, CqlSqlTranslator child)
        {
            var manifest = "json_extract(" + parent.CanonicalColumn("PersistentValueJson") + ",'$.ChildRoleManifestJson')";
            return "(CASE WHEN " + MembershipObservationSql(parent) + "=0 THEN 0 WHEN " + manifest + " IS NULL THEN 1 "
                + "ELSE EXISTS (SELECT 1 FROM json_each("
                + manifest + ",'$.roles') AS role, json_each(role.value,'$.childIds') AS member "
                + "WHERE member.type='text' AND member.value=lower(" + child.CanonicalColumn("Id") + ")) END)";
        }

        internal string ScopedJoinChildPredicate(CqlSqlTranslator parent, string admittedParents)
        {
            HasRelationship = true;
            var parentId = parent.CanonicalColumn("Id");
            var childId = CanonicalColumn("Id");
            return "EXISTS (SELECT 1 FROM (" + admittedParents + ") AS admitted "
                + "JOIN Holon AS \"joinParent\" ON " + parentId + " COLLATE NOCASE = admitted.id "
                + "WHERE " + CanonicalColumn("ParentHolonId") + " COLLATE NOCASE = " + parentId
                + " AND " + childId + " COLLATE NOCASE <> " + parentId
                + " AND " + MembershipSql(parent, this) + ")";
        }

        private string VisibilitySql(CqlSqlTranslator child)
        {
            if (_access == null) return "1";
            var secured = CosmicQuery<Core.Holons.Holon>.Create().WithReadAccess(_access);
            if (secured.IsError) throw new System.NotSupportedException(secured.Message);
            return child.Translate(secured.Result.Predicates.Single());
        }

        /// <summary>
        /// "Any ancestor within the bound satisfies the predicate": the parent chain, one level per recursion, stopping as soon
        /// an ancestor matches. The depth bound ends every walk, so a loop in the data is harmless, and a parent that is not a
        /// stored holon (an avatar, a missing row) simply ends it. The ancestor need not be readable by the caller: the right
        /// comes from the flag the predicate tests.
        /// </summary>
        private string TranslateAncestor(CosmicQueryAnyAncestor ancestor)
        {
            var suffix = Parameters.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var walk = "u" + suffix;
            var up = new CqlSqlTranslator("a" + suffix, Parameters, _access, _relationshipDepth + 1);
            var upId = "lower(" + up.CanonicalColumn("Id") + ")";
            var empty = Bind(System.Guid.Empty.ToString("D"));
            // A parent equal to the holon's own creator is only the default: it is never walked to.
            string Parent(CqlSqlTranslator holon) => "(CASE WHEN lower(coalesce(" + holon.CanonicalColumn("ParentHolonId")
                + ",''))=lower(coalesce(" + holon.CanonicalColumn("CreatedByAvatarId") + ",'')) THEN " + empty
                + " ELSE lower(coalesce(" + holon.CanonicalColumn("ParentHolonId") + ",'')) END)";
            var upParent = Parent(up);
            var rootParent = Parent(this);
            var maximumDepth = Bind(ancestor.Traversal.MaximumDepth);
            var matched = "COALESCE((" + up.Translate(ancestor.Predicate) + "),0)<>0";
            return "(WITH RECURSIVE " + walk + "(parent,depth,matched) AS ("
                + "SELECT " + upParent + ",1," + matched + " FROM Holon AS \"" + up._table + "\" WHERE " + upId + "=" + rootParent
                + " AND " + rootParent + "<>" + empty + " UNION ALL "
                + "SELECT " + upParent + "," + walk + ".depth+1," + matched + " FROM " + walk
                + " JOIN Holon AS \"" + up._table + "\" ON " + upId + "=" + walk + ".parent"
                + " WHERE " + walk + ".matched=0 AND " + walk + ".depth<" + maximumDepth + " AND " + walk + ".parent<>" + empty + ") "
                + "SELECT coalesce(max(matched),0) FROM " + walk + ")";
        }

        private string TranslateDescendant(CosmicQueryAnyDescendant descendant)
        {
            HasTraversal = true;
            HasRelationship = true;
            var suffix = Parameters.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var walk = "w" + suffix;
            var parent = new CqlSqlTranslator("p" + suffix, Parameters, _access, _relationshipDepth + 1);
            var child = new CqlSqlTranslator("d" + suffix, Parameters, _access, _relationshipDepth + 1);
            var rootId = "lower(" + CanonicalColumn("Id") + ")";
            var childId = "lower(" + child.CanonicalColumn("Id") + ")";
            var childParent = "lower(" + child.CanonicalColumn("ParentHolonId") + ")";
            var maximumDepth = Bind(descendant.Traversal.MaximumDepth);
            var maximumNodes = Bind(descendant.Traversal.MaximumNodes);
            var fetch = Bind(descendant.Traversal.MaximumNodes + 1);
            var visibility = VisibilitySql(child);
            var predicate = child.Translate(descendant.Predicate);
            var nested = CosmicScalarCapabilities.HasAllChildren(new[] { descendant.Predicate })
                || CosmicScalarCapabilities.HasAllDescendants(new[] { descendant.Predicate });
            var candidateMatch = nested
                ? "(SELECT coalesce(sum(" + child.ProtectTraversalScope(new[] { descendant.Predicate },
                    "CASE WHEN COALESCE((" + predicate + "),0)<>0 THEN 1 ELSE 0 END") + "),0)>0 FROM " + walk
                    + " JOIN Holon AS \"" + child._table + "\" ON " + child.CanonicalColumn("Id") + "=" + walk + ".id)"
                : "EXISTS(SELECT 1 FROM " + walk + " JOIN Holon AS \"" + child._table + "\" ON "
                    + child.CanonicalColumn("Id") + "=" + walk + ".id WHERE (" + predicate + "))";
            return "(CASE WHEN " + MembershipObservationSql(this) + "=0 THEN 0 ELSE (WITH RECURSIVE " + walk + "(id,depth,path,cycle) AS ("
                + "SELECT " + child.CanonicalColumn("Id") + ",1,'|'||" + rootId + "||'|'||" + childId + "||'|'," + childId + "=" + rootId
                + " FROM Holon AS \"" + child._table + "\" WHERE " + childParent + "=" + rootId
                + " AND " + MembershipSql(this, child) + " AND (" + visibility + ") UNION ALL "
                + "SELECT " + child.CanonicalColumn("Id") + "," + walk + ".depth+1," + walk + ".path||" + childId + "||'|',"
                + "instr(" + walk + ".path,'|'||" + childId + "||'|')>0 FROM " + walk
                + " JOIN Holon AS \"" + parent._table + "\" ON lower(" + parent.CanonicalColumn("Id") + ")=lower(" + walk + ".id)"
                + " JOIN Holon AS \"" + child._table + "\" ON " + childParent + "=lower(" + parent.CanonicalColumn("Id") + ")"
                + " WHERE " + walk + ".cycle=0 AND " + walk + ".depth<" + maximumDepth
                + " AND " + MembershipSql(parent, child) + " AND (" + visibility + ") LIMIT " + fetch + ") "
                + "SELECT CASE WHEN coalesce(max(cycle),0)>0 THEN " + SqliteCqlTraversalGuard.FunctionName + "(1)"
                + " WHEN count(*)>" + maximumNodes + " THEN " + SqliteCqlTraversalGuard.FunctionName + "(2)"
                + " ELSE " + candidateMatch + " END FROM " + walk + ") END)";
        }
    }
}
