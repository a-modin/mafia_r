# Winter road at the starting area

User-approved scope: improve road/snow/mud around the two starting cars without replacing vehicle or building models. Built-in Forward orthographic renderer remains.

1. Add shared deterministic WinterRoadSurface sampling for a bounded starting-area patch. Generate cached world colour/surface maps and repeating micro detail/normal assets in an editor WinterRoadBuilder. Modify existing asphalt renderers through their shared material, avoiding coplanar overlays.
2. Add a lit Standard surface shader combining rough asphalt, muddy slush, patchy snow, wet puddles and shallow packed tyre ruts; masked transition to the existing district. Add low irregular mesh snow ridges along the starting road edges with dirty inner edges, safe vehicle clearance and static colliders.
3. Allow ordinary moving tyres to leave tread marks on snow/slush in that patch. Preserve skid rules elsewhere. Light the existing bounded dynamic track mesh and supply its normals.
4. Tests: scene rebuild includes cached PBR textures and snow mesh, material/region is bounded, ordinary movement marks snow but not clean asphalt, original vehicle/traffic regressions pass. GPU-render day/dusk starting area to inspect texture scale and reflections. Save final scene and reopen Play Mode.
