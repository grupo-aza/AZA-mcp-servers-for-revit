import { z } from "zod";
import { FILE_TIMEOUT } from "./files.js";
import { runRevitCommand } from "./runRevitCommand.js";

const point = z.object({
  x: z.number().default(0),
  y: z.number().default(0),
  z: z.number().default(0),
});

const measure = z.union([z.number(), z.string()]);
const measureHelp = "A number, or the name of a parameter that then drives it";

const pathPoint = point.extend({
  via: point.optional().describe("Makes an arc, instead of a straight line, from this point to the next, passing through via"),
});

const loop = z
  .object({
    points: z.array(pathPoint).min(2).max(200).optional().describe("Corners in order; the last joins the first"),
    center: point.optional().describe("Together with diameter, a circle"),
    diameter: measure.optional().describe(measureHelp),
  })
  .describe("Points or a circle. Give the two coordinates that lie in the drawing plane: x and y on axis z, x and z on axis y, y and z on axis x");

const hideIn = z
  .array(z.enum(["plan", "front", "side", "coarse", "medium", "fine"]))
  .optional()
  .describe("Views and detail levels where it doesn't show");

const value = z.union([z.number(), z.string(), z.boolean()]);

/** What create_family and edit_family draw. */
export const familyContent = {
  category: z.string().optional().describe("For example 'OST_PlumbingFixtures' or 'OST_PipeAccessory'. Default: the template's"),
  partType: z
    .string()
    .optional()
    .describe("How pipes treat it, by Revit's PartType: 'ValveBreaksInto' for valves that insert_on_pipes puts in the middle of a pipe, 'Elbow', 'Tee', 'Union', 'Normal'. A wrong name lists them all"),
  parameters: z
    .array(
      z.object({
        name: z.string(),
        kind: z
          .enum(["length", "angle", "number", "integer", "yesNo", "text", "material", "area", "volume", "pipeSize", "url"])
          .optional()
          .describe("Needed for a new parameter. Leave it out for one that the template or family already has"),
        instance: z.boolean().optional().describe("Each piece has its own value, instead of each type. Default: false"),
        value: value.optional().describe("In mm, degrees, m² or m³; a material by name, created if missing. Draw the geometry with these values"),
        formula: z
          .string()
          .optional()
          .describe("In Revit's own syntax and language, such as 'Largura - 2 * Parede'. Put units on lengths: 'Altura + 50 mm'. Give value too, equal to the formula's result. In edit_family, an empty text removes the formula"),
      })
    )
    .max(200)
    .optional(),
  types: z
    .array(
      z.object({
        name: z.string(),
        values: z.record(value).optional().describe("Parameter values of this type, by parameter name. The others keep the parameter's value"),
      })
    )
    .max(200)
    .optional(),
  planes: z
    .array(
      z.object({
        name: z.string(),
        axis: z.enum(["x", "y", "z"]).describe("Direction it faces: x for a plane at a given x"),
        at: z.number(),
      })
    )
    .max(100)
    .optional()
    .describe("Reference planes, for what sizes doesn't cover"),
  sizes: z
    .array(
      z.object({
        parameter: z.string().describe("A length parameter"),
        axis: z.enum(["x", "y", "z"]),
        centered: z.boolean().optional().describe("Planes on both sides of the centre. Default: true for x and y, false for z"),
        from: z.string().optional().describe("When not centred, the plane it starts from. Default: centerX, centerY or level"),
        names: z.array(z.string()).max(2).optional().describe("Names of the planes. Default: 'Largura -' and 'Largura +' for the parameter Largura; only the '+' one when not centred"),
      })
    )
    .max(50)
    .optional()
    .describe("The simplest way to make a size parametric: creates reference planes whose distance is the parameter. Straight faces drawn exactly on them then move with them"),
  dimensions: z
    .array(
      z.object({
        planes: z.array(z.string()).min(2).max(20).describe("Names of reference planes; centerX, centerY and level always work"),
        parameter: z.string().optional().describe("Drives the distance between two planes"),
        equal: z.boolean().optional().describe("Keeps three or more planes equally spaced"),
      })
    )
    .max(100)
    .optional(),
  forms: z
    .array(
      z.object({
        name: z.string().optional().describe("Lets cuts and connectors refer to it"),
        kind: z.enum(["extrusion", "revolution", "sweep", "blend"]),
        void: z.boolean().optional().describe("Cuts instead of filling"),
        cuts: z.array(z.string()).optional().describe("For a void: names of the solids it cuts. Default: all"),
        plane: z
          .object({
            axis: z.enum(["x", "y", "z"]).optional(),
            at: z.number().optional(),
            name: z.string().optional().describe("A reference plane instead of axis and at; what is drawn on it moves with it"),
          })
          .optional()
          .describe("Where the profile is drawn, or the path of a sweep. Default: axis z at 0"),
        profile: z
          .array(loop)
          .min(1)
          .max(50)
          .describe("First the outline, then any holes. In a sweep, x and y measured from the path, across it"),
        from: measure.optional().describe(`Extrusion and blend: start, measured from the plane along its axis. ${measureHelp}. Default: 0`),
        to: measure.optional().describe(`Extrusion and blend: end, measured the same way. ${measureHelp}`),
        topProfile: loop.optional().describe("Blend: the outline at the far end"),
        axisFrom: point.optional().describe("Revolution: a point on the axis it turns around"),
        axisTo: point.optional(),
        startAngle: z.number().optional(),
        endAngle: z.number().optional().describe("Default: 360"),
        path: loop.optional().describe("Sweep: the path, open unless its ends meet"),
        material: z.string().optional().describe("Name of a material, or of a material parameter"),
        subcategory: z.string().optional().describe("Created if missing"),
        visibleParameter: z.string().optional().describe("A yesNo parameter that shows or hides it"),
        hideIn,
      })
    )
    .max(200)
    .optional()
    .describe("Solids and voids of a 3D family"),
  connectors: z
    .array(
      z.object({
        form: z.string().optional().describe("The solid it sits on"),
        direction: point.describe("The way out of the piece, such as {x: 1}. It goes on the flat face that looks there, at its centre"),
        at: point.optional().describe("Picks the nearest face when several look the same way"),
        diameter: measure.describe(`${measureHelp}. In mm, the nominal diameter of the pipe`),
        system: z.string().describe("Sanitary, Vent, DomesticColdWater, DomesticHotWater, OtherPipe, Fitting for pieces that take the system of the pipe, Global for equipment... A wrong name lists them all"),
        flow: z.enum(["in", "out", "both"]).optional().describe("Seen from the piece. Default: both"),
        linkedTo: z.number().int().positive().optional().describe("Position in this list, from 1, of the connector through which the flow goes on"),
      })
    )
    .max(50)
    .optional()
    .describe("Where pipes connect"),
  lines: z
    .array(
      z.object({
        view: z.enum(["plan", "front", "side"]).optional().describe("3D families: symbolic lines, seen only in this direction. Default: plan"),
        points: z.array(pathPoint).min(2).max(500).optional(),
        closed: z.boolean().optional(),
        center: point.optional().describe("Together with diameter, a circle"),
        diameter: measure.optional().describe(measureHelp),
        subcategory: z.string().optional().describe("Created if missing"),
        visibleParameter: z.string().optional(),
        hideIn,
      })
    )
    .max(500)
    .optional()
    .describe("Lines of a 2D family, or symbols such as the swing of a door"),
  regions: z
    .array(z.object({ loops: z.array(loop).min(1).max(50), type: z.string().optional().describe("Name or id of a filled region type of the family") }))
    .max(100)
    .optional()
    .describe("Filled areas of a 2D family"),
  texts: z
    .array(
      z.object({
        text: z.string(),
        at: point,
        size: z.number().positive().optional().describe("Height in mm on paper"),
        align: z.enum(["left", "center", "right"]).optional(),
      })
    )
    .max(100)
    .optional()
    .describe("Fixed texts of a 2D family. Revit has no way to create labels, which show a parameter in a tag: for those, change a copy of a tag that already has them"),
  folder: z.string().optional().describe("Full path of the folder to save the .rfa to. Default: a folder 'Familias' beside the model's file"),
  overwrite: z.boolean().optional().describe("Replace a file of the same name. Only if the user agreed"),
  onlyPreview: z.boolean().optional().describe("Build it, return the picture and sizes, and keep nothing. Good for getting a complex family right"),
  pixels: z.number().int().min(256).max(2000).optional().describe("Longer side of the picture. Default: 900"),
};

export const FAMILY_HELP =
  "Coordinates in mm from the family's origin: x to the right, y to the back, z up. Every type is tried, and nothing is kept if one doesn't work. Returns a picture: look at it, read notes, and check typesTried against the sizes you expected.";

/** Runs a command that returns the family's picture. */
export async function makeFamily(command: string, args: Record<string, unknown>) {
  const result = await runRevitCommand(command, args, FILE_TIMEOUT);
  if (result.isError) {
    return result;
  }

  const { image, ...details } = JSON.parse(result.content[0].text);
  return {
    content: [
      { type: "image" as const, data: image, mimeType: "image/png" },
      { type: "text" as const, text: JSON.stringify(details, null, 2) },
    ],
  };
}
