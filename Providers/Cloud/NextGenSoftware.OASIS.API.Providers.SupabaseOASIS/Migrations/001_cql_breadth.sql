-- COSMIC CQL breadth for SupabaseOASIS (comparisons, string operators, NOT, metadata, ordering).
--
-- ADDITIVE and IDEMPOTENT: it only adds three generated columns and two indexes to public.oasis_holons,
-- derived from data_json. No existing column or row is changed or removed, existing reads and writes keep
-- working before and after it, and running it twice is a no-op.
--
-- Cost to know about: adding a STORED generated column rewrites the table once under an ACCESS EXCLUSIVE lock
-- (data is preserved). On a large production table apply it in a maintenance window. Never run this against a
-- hosted or shared database without the owner's approval.
--
-- Until it is applied SupabaseOASIS stays identity-only; activation detects the columns and enables breadth.
-- Keys are the camelCase names SupabaseOASIS serializes (name, description, metaData).

ALTER TABLE public.oasis_holons
    ADD COLUMN IF NOT EXISTS cql_doc jsonb GENERATED ALWAYS AS (data_json::jsonb) STORED;
ALTER TABLE public.oasis_holons
    ADD COLUMN IF NOT EXISTS cql_name text COLLATE "C" GENERATED ALWAYS AS (data_json::jsonb ->> 'name') STORED;
ALTER TABLE public.oasis_holons
    ADD COLUMN IF NOT EXISTS cql_description text COLLATE "C" GENERATED ALWAYS AS (data_json::jsonb ->> 'description') STORED;

CREATE INDEX IF NOT EXISTS oasis_holons_cql_name_idx ON public.oasis_holons (cql_name);
CREATE INDEX IF NOT EXISTS oasis_holons_cql_description_idx ON public.oasis_holons (cql_description);

-- The API role must be able to read the new columns (writes never include them).
-- GRANT SELECT ON public.oasis_holons TO <your api role>;   -- already covers new columns when granted table-wide

NOTIFY pgrst, 'reload schema';
