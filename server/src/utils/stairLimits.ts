import { z } from "zod";

/** What a stair is checked against. */
export const stairLimits = z
  .object({
    minRiser: z.number().positive().optional().describe("Default: 160"),
    maxRiser: z.number().positive().optional().describe("Default: 180"),
    minTread: z.number().positive().optional().describe("Default: 280"),
    maxTread: z.number().positive().optional().describe("Default: 320"),
    minStep: z.number().positive().optional().describe("Two risers plus a tread. Default: 630"),
    maxStep: z.number().positive().optional().describe("Default: 650"),
    minWidth: z.number().positive().optional().describe("Default: 1200"),
    maxRunHeight: z.number().positive().optional().describe("Climb without a landing. Default: 3200"),
  })
  .describe("In mm. The defaults are those of NBR 9050. Change them if another rule applies, such as the fire department's");
