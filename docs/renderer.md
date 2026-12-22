# The renderer

A software portrait studio in about 1,500 lines of C#, with no dependencies
beyond the BCL. It exists because a head generator is only as honest as the
pictures you judge it by, and the previous attempt at this idea died of nobody
looking at the faces.

The design goal isn't beauty. It's fairness. A lumpy cheek should look lumpy,
but it shouldn't look lumpy because a wide lens was 40 cm from the nose, or
because nothing cast a shadow, or because the skin cut to black along the
terminator. Everything below serves that, and where photographic convention and
honesty disagree — tone mapping is the clearest case — honesty wins.

## The camera

A 20° vertical field of view, which is roughly an 85–100 mm lens in portrait
orientation, puts the camera about 1.2 m from the head. A few degrees of
elevation puts the lens near eye level rather than at the chin, which is where
a portrait photographer would stand and what keeps nostrils from dominating a
front view.

Framing is canonical by default: the same aim point and the same distance for
every person, covering 0.42 m vertically, with headroom above the hair. An
auto-fit per person would quietly erase exactly the size differences a contact
sheet exists to show. The renderer does pull back if a crown or a shoulder
would genuinely leave the frame, and it deliberately lets long hair run out of
the bottom, because that's normal photography while photographing one person
from further away than everyone else isn't.

## The lights

Three lights, placed relative to the camera so a profile is lit as carefully
as a front view.

The **key** comes from upper left-front, warm, and it's the only light that
casts a shadow. One shadow is what a face needs to explain itself — the nose
shades a cheek, the brow shades the eye socket — while three shadows just make
mud. The key sits well around to the left and clearly dominates, because a
front view only shows you a nose bridge and a cheek if the light is directional
enough to shade them differently from the forehead. The **fill** is cooler,
much weaker, and low on the right; the colour split
between the lights is what stops the shadow side reading as the same skin with
the brightness turned down. The **rim** sits behind and above, and its whole
job is separating dark hair from a dark backdrop. Hemisphere ambient underneath
means the crown picks up cool sky and the jaw picks up warm bounce.

### Shadows

A 1024² shadow map from the key, covering just the head, so depth samples land
under a millimetre apart. Sixteen Poisson taps turn that into the few
millimetres of penumbra a softbox at arm's length produces. Self-shadowing
acne is handled with a normal offset rather than a fat depth bias: moving the
sample point a millimetre and a half off the surface along its own normal cures
acne where the surface runs at a grazing angle to the light, while leaving
contact shadows — hair on forehead, eyelid on eyeball — still attached to
whatever casts them. Cut-out textures are alpha-tested in the shadow pass too,
so a gap in the hair doesn't cast a solid shadow on the forehead behind it.

This is the single most valuable thing in the renderer after the normals.
Without it a nose is a shading gradient; with it the face acquires depth you
can actually judge.

### Materials

The model carries no material records, so the renderer infers a small set from
mesh names. That's a deliberate, contained guess: the names the core uses
already say what the surface is, and anything unrecognised gets skin, which is
the safe middle of the range.

**Skin** gets a diffuse wrap of 0.36, which is the cheap stand-in for subsurface
scattering. Light enters, travels a few millimetres and leaves past the
geometric terminator, so a cheek never cuts to black along a hard line the way
matte plastic does. The terminator also gets a whisper of red, because the
light that makes that journey has been filtered by blood. The specular is broad
and weak — skin has an oil film, not a clearcoat.

**Eyes** are nearly wet, with a tight strong highlight, because the catchlight
is most of what makes an eye read as alive rather than painted on. **Hair**
wraps less, since a hair mass really does go dark on its shadow side, and gets
a tighter highlight plus a fresnel sheen to suggest the anisotropic streak a
real hair shader would produce along the strands. Order matters in the
classifier, incidentally: `eyelids-left` contains "eye", and giving an eyelid a
cornea's catchlight is a memorable kind of wrong.

## Rasterisation and colour

Perspective-correct interpolation of position, normal, UV and vertex colour,
with lighting evaluated per pixel. Textures are trilinear with a full mip chain
built in premultiplied linear light, and the mip level comes from each
triangle's texel area against its screen area. Mipmaps earn their keep even
with supersampling: stubble sits near one texel per output pixel across the
face but compresses hard toward the silhouette and in profile, and bilinear
alone turns that compression into shimmering speckle that reads as bad
geometry. Premultiplying before the box filter keeps transparent texels from
bleeding a dark fringe into cut-out edges.

Transparency is cut-out rather than blended. Hair cards and lashes want a crisp
edge and correct depth, and supersampling gives that edge its partial coverage
back at resolve time. Discarding before the depth write is what lets skin show
through a gap in the hair.

Triangles are binned into horizontal bands so bands can rasterise in parallel
without ever touching the same pixel. Rendering twice gives identical pixels,
and there's a test that says so.

Everything shades in linear light. Textures and vertex colours come in as sRGB
and are converted once, up front; supersamples are box-filtered in linear,
because filtering after the sRGB encode darkens every silhouette edge into a
dirty outline around the hair. The final curve is a highlight rolloff with a
knee at 0.82 and nothing below it touched. A full filmic curve would look more
photographic and would also misreport the albedo, which is the opposite of what
these renders are for.

The backdrop is seamless studio paper: a vertical gradient where the wall
becomes the floor, a broad pool of light behind the head so dark hair always
has something lighter to silhouette against, and a gentle vignette. A flat fill
would have been easier and would have looked like a CAD viewport.

## Culling, and why it isn't forgiving

Closed meshes are culled properly against the core's documented convention,
counter-clockwise seen from outside. Hair, ears, eyelids, brows and lashes are
double-sided because they're open shells.

The renderer could detect an inside-out mesh and flip it, and it deliberately
doesn't. That bug actually happened during development, in the core's lofted
meshes, and the symptom wasn't "the winding is backwards" — it was a head in
uniform dark brown whose skin texture looked blurred to a flat colour. Correct
culling had removed the face, so the camera was looking at the inside of the
back of the skull, which the shadow map quite correctly put in shadow and which
has no lips to show. Both symptoms were reported against the renderer before
anyone measured a signed volume.

Silently repairing that would have made the portrait look right while the OBJ
export and the Godot adapter stayed inside out. Instead `ModelDiagnostics`
measures signed volume and the CLI prints a warning that names the meshes and
says what to do. `--double-sided` is there for looking at the geometry in the
meantime, and the test suite fails on inside-out closed meshes with the
evidence attached.

## What's not here

No ambient occlusion pass, because depth-based AO at this scale mostly produces
halos around the nose and the shadow map already does the real work. No
anisotropic hair shading, no true subsurface scattering, no depth of field —
a portrait lens at 1.2 m would have some, but blurring the ears is a strange
thing to do to a picture you're judging ears from. The PNG encoder is
hand-written, with per-row filter selection and `ZLibStream` for the deflate;
the tests decode its output with an independent reader that verifies every CRC
and undoes all five filters, since checking a signature and two dimensions
would miss exactly the bugs a hand-written encoder is likely to have.
