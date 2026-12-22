# Visual QA log

Seven loops of render, look, list what is visibly wrong, change the
geometry or paint, render again. The images for every loop are in
`renders/iterations/loop1/` through `loop7/`, each with Adam, Eve and
seeds 3, 17, 42 and 88 from the front, three-quarters and profile, plus
a contact sheet. This project exists because the JavaScript prototype it
replaces was never looked at, so the log is the point, not paperwork.

## Loops 1-3: the camera was inside the skull

The first render was a dark brown mask with normal-looking eyelids and
ears. Turning shadows off made it lighter but still featureless: no
lips, no nostrils, no stubble, even though the skin texture clearly
contained all three. I widened the skull, moved the ears in, lowered the
hairline and painted much stronger contrast, and the face stayed blank.

The cause turned out to be triangle winding in the F# core. The head,
eyes and hair wound clockwise seen from outside, so correct backface
culling removed the face and the camera photographed the inside of the
back of the skull. The shadow map then correctly put that surface in the
shadow of the face in front of it, which is why shadows looked like the
bug. Eyelids and ears looked fine because the renderer draws open shells
double-sided. Signed volume proves it directly, and the test suite now
fails on it, so it can't come back quietly.

The lesson is worth keeping: I spent two loops fixing paint contrast on
a surface nobody could see. A red band painted where the mouth should be
didn't appear at all, and that was the experiment that should have come
first.

## Loop 4: the first real face

With winding fixed, lips, nostrils and stubble appeared immediately —
along with every exaggeration from loops 2 and 3, now fully visible. The
mouth was too wide and clownish, the nose was long with a black patch
under the tip, the eyes bulged, stubble read as a dark beard mask, and
the hair was a shiny helmet with a straight fringe.

## Loop 5: pulling the exaggerations back

Nose projection down, nostrils smaller, mouth narrower, lip colour less
saturated, stubble lighter, eyeballs moved back into the sockets,
aperture tightened. The heads became recognisably people, but a
horizontal crease now ran from the mouth corners across both cheeks,
and Eve's hair still framed her face like a curtain with a hard fringe.

## Loop 6: a Gaussian never really ends

The cheek crease was the mouth's parting-line groove: a Gaussian with a
22 mm sigma still displaces skin 50 mm out, and shading is very good at
finding that. The groove, lips and mental crease moved to high-power
plateaus with a real cutoff. Hair also stopped standing proud of the
forehead — the shell offset now fades in from the edge — and the
hairline rose to something less like a fringe.

## Loop 7: spacing

The mouth sat 13 mm below the nose, which is too close; the landmark
moved down so the philtrum has room to exist. Front, three-quarter and
profile views of Adam, Eve and the four seeds are now coherent stylised
heads, and `renders/final/contact-sheet.png` is this loop.

## What still looks rough

- Hair is a smooth shell. It frames the face correctly, but it shines
  like a helmet at the crown, its back edge is a straight cut in
  profile, and long hair falls in a cloth-like sheet. Real hair means
  cards or strands, which is a different project.
- Ears are flat slabs with a painted inner shape. They no longer stick
  out, but nobody would call them ears up close.
- Eye whites show too much at the corners, especially in profile, and
  the lids don't have a real crease.
- Lips depend partly on paint. The geometry carries the groove and the
  volume, but the colour edge does more work than it should.
- Skin is smooth and even. Freckles and stubble help, but there are no
  pores, no asymmetry worth mentioning, and necks are all the same
  length.
- Random seeds stay human, but the population is narrow: this is one
  stylised family of faces, not a diverse crowd.

None of that is hidden by the test numbers. The generator is a clean,
deterministic, fixed-topology foundation whose output you can look at
without flinching; it isn't a production character pipeline.

## Loops 8-18: the rebuild after studying open-source projects

The loop 7 result wasn't good enough, and the log above was too kind to it.
Faces were long and narrow, eyes stared, noses were tubes, and hair was a
glossy helmet. Before tuning anything else we studied MakeHuman, MPFB2,
MB-Lab, ICT-FaceKit, the Basel Face Model, FLAME and GNM, with licences
checked from primary sources; `docs/open-source-research.md` has the
findings and the boundary we kept. No mesh, target or code came across.

- **Loop 8, proportions.** The camera turned out to be innocent: the
  projection is isotropic and the head's bounding box was already near
  measured anthropometry. The lit frontal plane was narrow, though, so the
  head read long. We widened the frontal plane, cheeks and jaw, raised the
  chin and lower face, flared the neck into shoulders, recessed the eyeballs
  (the cornea had sat 11 mm in front of the socket) and shrank the aperture
  from 35 mm to about 30. Eyes stopped staring immediately; the face went
  flat and blocky in exchange.
- **Loop 9, planes and light.** Midface projection, frontal eminences,
  temple lines, zygomatic arches, a mandible angle and an under-jaw turn,
  following the muscle-loop layout production topology uses. The baked
  ambient occlusion came down hard — it was painting a black moustache under
  every nose — and the studio got a real fill light.
- **Loops 10-13, hair cards.** A scalp cap plus two layers of fixed locks
  with an alpha strand texture, per the production guides. The first version
  was a bowl cut with striped ribbons; strands got finer and subtler, the
  cap stopped hanging like cloth, and ears gained a helix, antihelix, concha
  and tragus.
- **Loops 14-18, population and hairline.** A sheet of Adam, Eve and six
  seeds (including 2221 and 3553) showed the fringe problem was universal:
  front locks ending at the hairline read as bangs no matter what. Front
  locks now hug the head with no alpha tips, the cap edge aligns under them,
  cards no longer cast dirt-like shadows on the cap, and the framing cropped
  in so long hair leaves the frame instead of ending in a straight cut.

## Where that leaves the faces

Better, and still uncanny. Eyes sit in their sockets with lid coverage,
proportions are human, hair has locks and broken edges, and seeds differ
more than they did. But the forehead is still a smooth slab, the nose and
mouth still lean on shading, long hair still falls too uniformly, jaw-open
has no teeth or mouth cavity behind it, and everyone is clearly from one
family. The research note explains why: every project that looks good starts
from a sculpted or scanned loop-topology base mesh. An analytic loft has a
ceiling, and we're near it. Hand-authoring a loop topology in code and
subdividing it is the next real step, not loop 19.

## Loops 19-34: the analytic surface is gone

Loop 18 ended by naming the next step, and this is that step. The loft
plus Gaussian displacement field was abandoned because its defects were
structural, not parametric: a surface defined as cross-sections plus
bumps has no rings around the eyes or mouth, so lids and lips can only
ever be shading; the nose was a bump on a cylinder; expressions moved
vertices through features instead of moving the features themselves.
Eighteen loops of tuning moved the proportions and never touched any of
that, which is what a demonstrated ceiling looks like.

The replacement is a hand-authored control cage (562 vertices, 570
faces) defined in code in millimetres, subdivided three levels with
Catmull-Clark, exact boundary curves and semi-sharp creases. The target
also changed on purpose: coherent stylisation over pseudo-realism, every
time the two conflicted. Bigger eyes, a shorter cranium, a smaller nose
and mouth, matte materials, hair as designed locks, and a sweater over
the bust, because a skin-coloured shoulder pedestal was half of why
everyone looked like a mannequin.

- **Loop 19, clay.** A `--clay` mode came first, so form could be judged
  before paint helped it. The head was immediately a different object:
  nose, lip roll, cheeks, jaw and under-jaw turn all exist untextured.
  The parts were the problem — brows floated as sticks, lashes were wire
  ovals, ears were polygonal rings. Tubes now resample their curves as
  splines, the lower lash is gone, and ear rings have real resolution.
- **Loops 20-23, first colour.** The mouth hung open showing teeth, eyes
  stared, hair was rope with a cap band at the hairline, and the garment
  was a cone. The dark mouth band turned out to be vertex colour bleeding
  across the lip-roll strip, not an open slit. Hair became a sculpted cap
  as the main mass, with locks only breaking the silhouette.
- **Loops 24-28, hair and framing.** Parted locks now travel to the
  temples before hanging, which is the whole difference between a parting
  and a curtain. The skin blob at the back of the skull was the cap's
  elliptical plan letting the side-back corners through; the cap is a
  superellipse in both directions now. The camera's rescue logic was
  re-aiming at the bounds centre whenever hair was long, shrinking Eve
  in every sheet. Hair left the shadow map, because lock shadows were
  striping the cap and face.
- **Loops 29-31, population.** Much wider clumps finally read as designed
  hair on the short cut. A sheet of Adam, Eve and seeds 3, 17, 42, 88,
  2221 and 3553 showed staring eyes and blown-up mouths on some seeds, so
  apertures and lips came down and morph extremes are clamped.
- **Loops 32-33, expressions.** The smile worked first time — corners
  travel along the nasolabial chain and upper teeth show. The blink left
  irises poking out under the lid until the closed lid also came forward
  over the cornea, and the tongue stuck out of the jaw until it was
  anchored to the rotated lower lip instead of a fixed depth.
- **Loop 34, profiles.** Raising the hairline at the sides took the bowl
  off the short cut in profile. Long hair in profile is still the weakest
  view in the project.

## Where that leaves the faces now

A coherent stylised cast, which is what the rewrite was for, and not a
realistic one. The clay head reads as a human head from front,
three-quarter and profile; expressions move features instead of fighting
them; seeds differ in hair, proportions, colouring and clothes. Bluntly,
what remains: eyes are doll-like and still a little wide, noses are soft
with nostrils that read as dots from the front, long hair falls in heavy
sheets with a knot where parted locks bend at the temple, the long-hair
profile is mostly hair, ears are simple, and the population's bone
structure varies less than its haircuts do. The next honest work is more
control points in the nose and eye rings and a better long-hair posing,
not another architecture.

## Loops 35-44: the appeal pass

Loop 34's cast had the right architecture and still read doll-like and
slightly sad. That turned out to be tuning, and mostly numbers nobody
had checked against a ruler since the cage was authored.

- **Loop 35, eyes and brows.** The aperture was 35 x 13.5 mm with its
  peak over the inner third, the iris measured 17.7 mm, the cornea sat
  several millimetres in front of the lids, and the brows floated some
  20 mm above the lash line as thin arcs. The aperture is now 32 x 10.2
  with a flatter top line, the iris about 13.5, the eyeball recessed so
  the upper lid covers the top of the iris, and the brows sit on the
  ridge about 13 mm up, 6-8 mm tall, inner ends lower than the arch.
  Inner corners are 35 mm apart against a 38 mm nose. Eyes stopped
  staring immediately; the first version was a touch stern, so loop 37
  put some arch back.
- **Loops 36-37, mouth.** The cage claimed a 54 mm mouth, but
  subdivision pulls a corner toward its neighbours and the lip colour
  faded before it, so renders measured nearer 41 mm, with corners a
  touch below the parting line. Corners now end under the inner edge of
  the iris, a millimetre above the centre line, and the lower lip has
  real volume. Loop 36 overshot into a pout and loop 37 pulled the
  projection back.
- **Loop 38, the hair cap.** The cap stood 12 mm clear of the skull on
  every axis, plus volume applied equally to width, height and depth,
  which put the sides about 16 mm clear of the head and the front edge
  20 mm in front of the forehead. That is the whole mushroom. Clearance
  is a few millimetres now, volume mostly goes up, the cap edge touches
  skin and thickens away from it, the hairline is lower in front with a
  temple corner, a sideburn lock and a nape that reaches the neck, and
  the swept short cut is no longer secretly a fringe. The tighter cap
  let the skull's side-back corners poke through, so loop 39 gave those
  corners their own clearance.
- **Loops 39-40, profile.** Eve's profile was a picture of a hair mass
  because the canonical camera aimed at the bounds centre and let the
  sides crop by 30%, and long hair is most of the depth. Profile-ish
  cameras now aim partway toward the face and crop far less, while front
  and three-quarter framing don't change. Parted front locks hang behind
  the ear instead of at the temple, with per-lock drift. Loop 39 swept
  every lock back equally and gathered the style into a ponytail; loop
  40 kept the sweep for front and side locks only, and short locks now
  hug the skull as it curves in instead of standing off as slabs.
- **Loop 41, nose.** Planes rather than size: a narrower dorsum edge, a
  tip standing a little proud of the supratip and columella, alar wings
  that curl under with a creased rim, and a deeper nostril pit. It
  stayed on the right side of creepy, so it stayed.
- **Loops 42-44, population and expressions.** The bend where parted
  locks turn down now spreads per lock, which mostly dissolves the
  temple knot. The blink check caught a real bug from loop 35: brows
  anchored to the aperture rode the lids down. They live on the orbital
  ring now, which doesn't move in a blink and does move in brow-raise
  and brow-lower. Smile, blink and jaw-open all hold up.

## Where that leaves the faces, honestly

The cast reads as coherent stylised characters now, and neutral finally
reads as neutral rather than surprised or sad. Bluntly, what remains:
long hair is still a set of heavy locks with a small tangle where the
front ones turn, and its profile is the weakest view; the parted styles
show a smooth triangle of cap between the locks; bangs end in a straighter
line than designed hair should; noses are still soft and nostrils still
read as small dots from the front; ears are simple and a little large;
some seeds pout slightly; and bone structure still varies less than
haircuts do. None of that needs another architecture. It needs more
control points in the nose and ears, and a long-hair posing that thinks
in layers over the shoulder rather than locks around a cap.
