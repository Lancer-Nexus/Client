# Asteroid exclusion zones: Retail static comparison (2026-10-30)

## Finding

Retail's `common.dll` owns the asteroid-field `Exclusion Zones` parser and
manager. It resolves each `exclusion` value through the Universe zone registry,
then stores separate per-zone controls for billboard exclusion, dynamic
asteroid exclusion, billboard count, and empty-cube frequency. The manager has
separate query paths for client asteroids, common asteroids, billboards, and
dynamic asteroids. This confirms more specific behavior than the Client's
current generic `ContainsPoint` filtering, but does not establish full visual
parity or the meanings of all distance and density values.

## Retail evidence

- `common.dll` SHA-256:
  `e6c08a7cfdfc5cf8c5d00047cc0b5e361bcaf31cdd91fe89f384d5920dd8c483`
- REA / Ghidra 12.1.4; complete evidence bundle:
  `/home/masterbee/Dokumente/FL/reverse-engineering/librelancer/exports/2026-10-30-asteroid-exclusion-common-retail.json`
- `CmnAsteroid::CAsteroidField::load` (`0x062a4c60`, Evidence
  `ev_8d827fe06c60ace29526f63d1a9046b75df852dbad574e6ab6d8e92e3a9c0875`)
  recognizes `[Exclusion Zones]`, resolves the `exclusion` name with
  `Universe::get_zone`, and adds the resolved zone to an
  `AsteroidExclusionZoneMgr`.
- The same loader stores `exclude_billboards`, `exclude_dynamic_asteroids`,
  `billboard_count`, and `empty_cube_frequency` on the most recently added
  zone. The two boolean settings take effect only for positive parsed integer
  values. Dynamic exclusion is enabled only for resolved zones whose reported
  zone type is 1 or 2.
- Each newly added Retail zone initializes its numeric empty-cube frequency
  to `-1` (`AsteroidExclusionZoneMgr::push_back`, Evidence
  `ev_0c897cde6ec6359b87f6ca48b134e50b1b60771e83de39ffdca56e0b2110cc5b`).
  The field loader stores `empty_cube_frequency` only when the parsed value
  is nonnegative. `is_cmnasteroid_excluded` walks zones in stored order; a
  containing zone with a negative value immediately excludes the cube, while
  each later containing zone with a nonnegative value replaces the output
  frequency (Evidence `ev_51abc176b2823c1a63715afdca7a69e553e29c0828585380a8e595a7122e42aa`).
  `push_back` appends each parsed exclusion, preserving loader order. This is
  distinct from the manager's distance sort used by other queries
  (`sort`, Evidence `ev_5886fd15e78729eb29b6047c9e4a76b658004555907a6ef6ac29367287f03161`).
- `AsteroidExclusionZoneMgr::is_excluded` dispatches distinct categories to
  dedicated checks. Billboard queries inspect the per-zone billboard flag and
  billboard count; dynamic-asteroid queries inspect the dynamic flag and a
  manager distance limit. Client-asteroid checks also use a distance limit
  and the zone's stored numeric value. Common-asteroid checks use a separate
  path. See bundle Evidence IDs `ev_62743a455cc7965e436a77a9bc72eaa2c961954b78860417f46b41b84910c145`,
  `ev_2af0a86b8fd7efbc3c9ac2a3ce6ed567d0e93ad56fd49da5bf0d5da0fbc1756e`,
  `ev_eeeceb3c608ea944ebc6a4313a9def0a986e9599f490f937761785e61036de4b`,
  `ev_f86bb3ad66dbb82d51702400a4d20f1f78d008b2bb2f392d75d3ef33806df11d`,
  and `ev_7b9d42a0a7e7ea50750dfaa9d1e309d02cb4a11f34f567041df6cace422d979d`.
- `AsteroidExclusionZone::update_dist` computes a zone-relative distance
  value as the squared inward distance from a sphere or ellipsoid boundary;
  outside the zone it stores zero. The assembly at `0x062bc810` confirms the
  center distance, shape radius query, subtraction and square. Evidence:
  `ev_593f8d19a2d9587e86c6dfe011856be2a78bd81bc7df017137b7fb3c95f36a51`.

### Retail Client loader

- `Freelancer.exe` SHA-256:
  `ea4cb797acb1a31a7841f67200fb022a056af4df7b2f7216f8ae6424cb6d1fe9`
- `FUN_00520850` calls the imported manager methods
  `get_max_billboard_count` and `normalize_billboard_density` after loading the
  field. It raises the global billboard count to at least the maximum zone
  `billboard_count`, then normalizes the global and per-zone counts against
  that maximum. Evidence: `ev_5306037fbaad0d8b86d6415ea84c7b161bf8ed87b2d0c6e1422511886660c4b4`,
  `ev_74d551e1f90a19fba8909dc34f49a448888bbdbec69c4cbb5c6709e97afadcb0`, and
  `ev_bfec36dc09be856099cac6c0f16e17b9e6ba423cd3a0271b636ab0ca61046795`.
- The manager constructor initializes its client-asteroid cutoff to squared
  distance `1,000,000` and its dynamic-asteroid cutoff to `250,000`
  (Evidence `ev_d719b9fbd63c29531943757d8c74acf3d8df9f69db81d33947126aaf52bf1d61`).
  `is_cliasteroid_excluded` compares the cached squared inward distance against
  the client cutoff and stops once a zone exceeds it (Evidence
  `ev_27b5efbba64d8b20b3d75632b32e8ff8566ab38dfdd387885a53289934c210d0`).
  Since `AsteroidExclusionZone::update_dist` stores squared boundary depth,
  the constructor default corresponds to 1,000 units. The setter squares its
  radius argument before storing it (Evidence
  `ev_902b66027cb60ed24117e35a269896d27c5111274c12ccb27b22bd0dc93f4e62`);
  whether the active Retail field-loading path overrides this default remains
  unresolved. The field-loader dossier does not show a direct setter call.
  The Retail Client loader sets the dynamic cutoff to squared distance `10,000`
  (100 units) through its setter call (loader Evidence
  `ev_5306037fbaad0d8b86d6415ea84c7b161bf8ed87b2d0c6e1422511886660c4b4`).
  The same loader evidence does not show an override of the client cutoff.
- The `is_excluded` dispatcher has a four-category jump table and calls
  `is_billboard_excluded` for category 2 (`ev_3dde7dd50ef4c79632e73d57ccd357169dd638b084b6ddd82162defa62f232b3`). The helper's data reference is at `0x063b7c80` (`ev_956b9df9581c2faad8096cfdc45a59b1f1fbaf87eb5dd14e79633089b037a1f1`). The Retail `Freelancer.exe` billboard builder calls the category-2 query per candidate; a true result clears that candidate's active flag. A false result may use the per-zone normalized density output (`ev_d3af5de1d2ca920680785576c00bea766d7748e733c605b919e73468e43d613f`).
- The manager query is virtual. The follow-up REA/Ghidra 12.1.4 dossiers for
  `is_cmnasteroid_excluded` (`0x062bc5e0`) and
  `is_dynamic_asteroid_excluded` (`0x062bc6e0`) confirm their category behavior,
  but do not recover their indirect callers. The common-asteroid query walks
  zones in stored order, calls each zone's containment virtual, returns excluded
  immediately for a negative zone density, and otherwise writes each matching
  density to its output parameter (so later matches overwrite earlier ones).
  The dynamic query walks zones in distance order, stops at the manager's
  squared-distance cutoff, and calls containment only when the dynamic-exclusion
  flag is set; a matching zone returns excluded. The zone density field mapping
  is inferred from the loader normalization and remains to be checked against
  the manager's data layout. These dossiers do not prove that all EXE indirect
  query callsites have been traced.
  query callsites have been traced. A direct Ghidra 12.1.4
  dossier for `is_billboard_excluded` (`0x062bc640`) confirms that any containing
  zone with `exclude_billboards` returns excluded immediately. Otherwise, the
  first containing zone with positive normalized density supplies the output;
  later density matches do not replace it. With no positive match, the caller's
  initialized global density remains in effect. The common-asteroid query at
  `0x062bc5e0` instead overwrites the output for each nonnegative matching zone,
  while a negative density immediately excludes. The dynamic query at
  `0x062bc6e0` walks sorted zone distances up to the manager cutoff and checks
  containment only for zones whose dynamic flag is set. These direct method
  dossiers still do not identify every indirect caller. The density member's
  layout mapping is corroborated by its loader normalization use but remains an
  inference until the zone structure is mapped independently.

## Client source comparison

`AsteroidFieldComponent` and `AsteroidFieldRenderer` now use a zone's
`EmptyCubeFrequency` for physical and visible asteroid cubes when all zones
containing that cube agree on the same frequency. Zones without a frequency
continue to suppress cubes. Conflicting overlaps continue to suppress cubes
until Retail's zone ordering is reproduced. Billboard candidates inside a zone
marked `ExcludeBillboards` are now rejected. Dynamic asteroid activation honors
`ExcludeDynamicAsteroids` for sphere/ellipsoid zones within the Retail 100-unit
boundary cutoff. The loader raises the billboard pool to the maximum of the field count and
positive zone counts, stores normalized global and per-zone density, and the
renderer now applies the Retail billboard-zone precedence. It uses a stable
position hash for candidate sampling; matched Retail visual parity remains
unverified. The common-asteroid consumer now filters cube centers with the returned
normalized density. REA/Ghidra evidence for `CAsteroidField::populate_asteroids_internal`
(`0x062a5dd0`, Evidence `ev_0880a42eaf3dc7ec99b99ef8c7de4f2cb8e154092053ee06266d6af3a62657f6`)
shows query category 1 and passes the resulting density into
`CAsteroidCube::init` at `0x062a6067`. The init method passes that value to
`compute_cube_orientation`, which gates whether the cube's asteroid instances
are populated. The Client uses a separate stable position hash as a deterministic
probability approximation; exact random sequence and visible parity remain
unknown. The implementation is not yet validated against matched runtime
captures. Common and dynamic indirect caller inventories remain incomplete.

## Remaining work

Trace remaining indirect client-, common-, and dynamic-asteroid query
callsites; determine whether any runtime path overrides the constructor's
client-asteroid cutoff and map the zone density member independently. Compare
matched Retail and Client captures to validate
candidate distribution and exclusion precedence. The cube-density,
dynamic-asteroid, and billboard-exclusion changes have not had a runtime or
visual-parity check.
