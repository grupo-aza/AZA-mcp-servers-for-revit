import { z } from "zod";

const field = z.string().describe("Name as in Revit's list of fields, in Revit's language, or a built-in name such as ALL_MODEL_MARK. 'count' is the number of elements");

/** What create_schedule and edit_schedule have in common. */
export const scheduleContent = {
  filters: z
    .array(
      z.object({
        field,
        operator: z.enum(["equals", "notEquals", "greater", "greaterOrEqual", "less", "lessOrEqual", "contains", "notContains", "beginsWith", "endsWith", "hasValue", "hasNoValue"]),
        value: z
          .union([z.string(), z.number(), z.boolean()])
          .optional()
          .describe("Numbers in the unit the project shows for this field. For levels, types and the like, the name some element shows"),
      })
    )
    .max(8)
    .optional()
    .describe("All must be met. Replaces the filters the schedule has; [] removes them"),
  sortBy: z
    .array(
      z.object({
        field,
        descending: z.boolean().optional(),
        header: z.boolean().optional().describe("A title row above each group"),
        footer: z.boolean().optional().describe("A row with the group's totals below it"),
        blankLine: z.boolean().optional(),
      })
    )
    .max(8)
    .optional()
    .describe("Sorts and groups, first field first. Replaces what the schedule has; [] removes it"),
  itemized: z.boolean().optional().describe("true: one row per element. false: one row for all that are equal in the sortBy fields"),
  grandTotal: z.boolean().optional().describe("A last row with the totals of the fields that have total"),
  showTitle: z.boolean().optional(),
  showHeaders: z.boolean().optional(),
  templateId: z.number().int().optional().describe("View template for schedules, from list_views with include templates"),
};

export const scheduleField = z.object({
  field,
  heading: z.string().optional().describe("Column title, if not the field's name"),
  hidden: z.boolean().optional(),
  total: z.boolean().optional().describe("Add the values up in totals and in rows that stand for several elements"),
  width: z.number().positive().optional().describe("Column width on the sheet, in mm"),
});
