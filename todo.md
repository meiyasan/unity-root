# TODO: from candidates to physics events

*2026-10-17. Status after the October GNN/eventbuilder work, and what remains to turn the
eventbuilder's output into proper physics events. Repos: vendor/eicrecon (branch
`meiyasan-event-builder`), vendor/sro-gnn (`feat/seg-reltime-count`), vendor/sro.*

## Where things stand

Today one child event (PhysicsEvent) is built per **trigger candidate**, not per **collision**:

- the trigger fires on a time/angle coincidence of fast hits and emits a candidate (t0);
- the unfolder builds one child per candidate with every hit gated to its window;
- the candidate GNN scores each child: P(fake), physics class (26 classes), number of
  credited collisions (0..4+) and a collision slot per hit (reject / slot1 / slot2 / slot3+);
- with `eventbuilder:candidate_gnn:veto=1`, rejected children are dropped.

So the GNN already **knows** which hits belong to which collision and what each collision
is, but nothing acts on it: a pile-up child still holds two or three collisions together,
and the class is a score, not an output label.

Measured on 10 held-out files (gated-slot3-w1 model, GNN behind the trigger): gate 98.4 %,
physics class 79.6 %, collision count 87.8 %, pile-up candidates fully separated 64.9 %;
about 19 % of real candidates carry 2+ collisions.

## 1. Segmentation: split pile-up children into one event per collision

- [ ] **Unfold per collision, not per candidate.** For a child whose count head says n >= 2
      (or whose segmentation has 2+ populated slots), emit one PhysicsEvent per slot: the
      hits labelled slotK, with t0 re-estimated from those hits only. Reject-labelled hits
      go nowhere (background), or into a separate "unassigned" collection for debugging.
- [ ] **Where:** a second unfolding level after CandidateGNN_factory (JANA cannot re-unfold
      a child in place), or move the GNN into a frame-level factory that scores all
      candidates of a frame in one pass and lets the unfolder emit per-collision children.
      The second keeps one unfold level and lets the GNN batch candidates (cheaper).
- [ ] **Hit ownership across candidates:** a hit can sit in two overlapping candidates;
      decide by the higher slot probability (needs the per-hit softmax, today only argmax
      is stored in CandidateGNNSegmentation).
- [ ] **Benchmark:** per-collision efficiency/purity of the split events (hits of the right
      collision / hits assigned), and tracking/clustering on split vs unsplit children.
- [ ] **Model limits to fix first:** third and later collisions (50.7 % of their hits on the
      right slot), silicon hits (63.1 % against 88.7 % for calorimeter; assign silicon hits
      through their ACTS track instead), collisions closer than 5 ns (13 % separated).

## 2. Event identification: physics class as an output, not a score

- [ ] **Per-event label:** write the class (argmax over the 26 physics classes, with its
      probability) and the collision count into the PhysicsEvent's own header/record, per
      split event (item 1), so downstream analyses can select on it.
- [ ] **Exclusive Q² labels:** ccdisq100 -> ccdisq1000 confusion (38 %) is a label overlap
      (vendor/sro Q2_CLASS_SEPARATION.md); regenerate with exclusive Q² bins, then retrain.
- [ ] **Calibrated probabilities:** temperature-scale the class softmax on held-out data so
      "P = 0.9" means 90 %.
- [ ] **Class list rework** (agreed earlier, not started): families vs fine classes, rho
      back in once its crashing events are screened, more mesonsf/upsilon statistics.

## 3. Event building with physics-event output

- [ ] **Output stream:** a PhysicsEvent per identified collision with: its hits (all
      detectors), clusters, tracks and reconstructed particles, the trigger record
      (EventBuilderInfo, TriggerFastHits/Tracklets/CaloClusters), the GNN verdict (class,
      probability, count, P(fake)), and a link back to the frame and candidate it came from.
- [ ] **Reconstruct only what is kept:** veto on (trigger && GNN) so ACTS/clustering run
      only on accepted collisions; measure the saving at full reconstruction cost.
- [ ] **Frame bookkeeping:** background-only remainder per frame (hits not assigned to any
      collision) for occupancy studies, written at frame level.
- [ ] **Unfolder throughput:** the single-threaded unfolder (about 13 ms per child) now sets
      the wall time (82 % of thread time idle); sort each collection by time once per frame
      and binary-search each candidate's window instead of scanning all hits per candidate.
- [ ] **Unity display:** read the per-collision events (hits coloured by slot, tracks from
      CentralTrackSegments, clusters, trigger explanation); the display file below has
      everything per candidate today.

## Open items carried over

- [ ] Calorimeter cluster time vs candidate t0: credited clusters mostly > 10 sigma off
      (BUGS.md item 17); calo-island efficiency 11.8 % is limited by it.
- [ ] Exclusive channels lose efficiency under any tighter trigger (dvcs, dvmp, urho): the
      hit-counting trigger at k = 2 stays the default; cluster counting and the
      compound-Poisson null are options (eicrecon a60d2f63, 195a146e).
- [ ] Upstream PR: branch needs the latest commits, a split decision, and a GitHub token
      valid <= 366 days. Nothing has been pushed.
- [ ] Benchmark noise: the residual code requests TOF*Shared collections that children do
      not carry (two JFactory exceptions per child, harmless but noisy).

## Files

- Models: `share/models/candidate-gnn-20261014-gated-slot3-w1.*` (best class/segmentation),
  `share/models/candidate-gnn-20261016-static-ctx.*` (2.6x cheaper GNN), each with a JSON
  sidecar (run options, metrics) and its benchmark PDF.
- Display file: `share/events/eventbuilder_display_20261017.edm4eic.root`.
- Results: vendor/sro-gnn `RESULTS_gated-slot3-w1.md`, `RESULTS_static-ctx.md`.
