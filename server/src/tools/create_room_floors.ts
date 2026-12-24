import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerCreateRoomFloorsTool(server: McpServer) {
  server.tool(
    "create_room_floors",
    "Create a finish floor with the exact shape of each room, with a type chosen by the room's name: for example laminate in bedrooms and tiles in bathrooms. It goes from wall face to wall face, around columns, and stops at the doors. Rooms no rule fits are listed. Running it again makes the floors again, on top of the first ones.",
    {
      rules: z
        .array(
          z.object({
            roomNames: z.array(z.string()).optional().describe("Parts of room names, e.g. quarto, suíte. Case and accents don't matter"),
            roomIds: z.array(z.number().int()).optional(),
            floorTypeId: z.number().int().describe("From get_available_family_types with OST_Floors. Make the type with set_type_layers if there is none"),
            offset: z.number().optional().describe("Top of the finish, in mm from the level. Default: 0. If the slab's top is at the level, use the type's thickness"),
            finishText: z.string().optional().describe("Also write this in the room's floor finish, for schedules"),
          })
        )
        .min(1)
        .max(50)
        .describe("The first that fits a room is used"),
      level: z.string().optional().describe("Name or id. Default: rooms of every level"),
    },
    async (args) => runRevitCommand("create_room_floors", args)
  );
}
