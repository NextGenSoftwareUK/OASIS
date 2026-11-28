# Neo4j Aura canonical implementation repair — 28 November2026

The Aura project had a separate3471-line implementation across7partial files, direct Neo4j.Driver4.4.0/Simple4.3.2 dependencies, and the same PackageId as the canonical provider. Several reads returned only names; NativeCodeGenesis returnedtrue while explicitly stating no code was generated. The constructor/namespace is retained as an entry into the canonical Neo4j provider, which owns actual storage/network operations, transport classification and driver lifecycle. Canonical Neo4j and COSMIC files are untouched.

The wrapper retains the same Neo4jOASIS provider identity. This is not a new independently admitted HyperDrive provider. The Aura package now has its own correct.Aura PackageId; publication is not performed. False IOASISSuperStar/code-generation admission and the independently replaceable Driver setter are removed, with migration boundaries in the project README. Existing old graph shapes and external setter consumers are not silently claimed compatible; the hosted/retained-data action stays separate.

Native acceptance pending: actual wrapper constructor,26sync+26async, two real provider-key modes and independent Driver+HTTP zero-application-data and required-marker checks on digest-pinned official Neo4j5.26.12 Community. Legacy hosted tests are not selected or run. No mock, local container/download/environment/build/database/output, shared Atlas, production graph, DNA/worker change or new owner action. Native baseline126/163 and registry89/126 remain unchanged until CI passes.

The canonical provider requires one validated migration admission schema marker. Native cleanup acceptance excludes no unknown state: only that exact marker may remain; application/version nodes and relationships must be absent. The owned CI volume, including the marker, is removed on teardown.

Accepted native CI46202018213:52/52plus2provider-key modes; independent data/relationships0, exactly1required schema marker; owned cleanup alltrue. Native baseline127/163; no hosted/old-schema/API-consumer certification. Earlier failed checks and their cleanup remain in the hash-bound native report.
