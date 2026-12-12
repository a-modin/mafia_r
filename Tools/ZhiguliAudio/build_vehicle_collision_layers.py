"""Render dry sheet-metal deformation. Glass is triggered separately by damage."""
from build_material_impacts import FOLD, OUTSIDE, bake, layer


def build():
    for i, pitch in enumerate((1., .92, 1.08), 1):
        for band in ("Light", "Heavy"):
            heavy = band == "Heavy"
            # Stagger the panel collapse behind the obstacle's initial transient.
            bake("CarBody/" + band, i, .76 if heavy else .58,
                 layer(OUTSIDE, 3.652, .31 if heavy else .145, .94*pitch,
                       .84, .027, 125, 1250),
                 layer(FOLD, .148, .37 if heavy else .19, .94/pitch,
                       1, .052, 240, 3900),
                 layer(OUTSIDE, 3.81, .27 if heavy else .13, 1.08*pitch,
                       .44 if heavy else .24, .11, 450, 4600))


if __name__ == "__main__":
    build()
