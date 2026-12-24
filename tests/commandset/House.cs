using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;

namespace RevitMCPCommandSet.Tests;

/// <summary>Two rooms side by side on the lowest level, 4 x 3 m and 2.5 x 3 m inside, with their tags in a plan.</summary>
internal sealed class House
{
    public Level Level { get; private set; }
    public ViewPlan Plan { get; private set; }
    public List<Wall> Walls { get; private set; }
    public Room Bedroom { get; private set; }
    public Room Bathroom { get; private set; }
    public List<RoomTag> Tags { get; private set; }

    public static House Build(Document doc) => TestModels.Change(doc, () =>
    {
        const double thickness = 200;
        WallType type = TestModels.All<WallType>(doc).First(t => t.Kind == WallKind.Basic && Math.Abs(t.Width * 304.8 - thickness) < 0.01);
        var house = new House { Level = TestModels.All<Level>(doc).OrderBy(l => l.Elevation).First() };
        house.Plan = ViewPlan.Create(doc, TestModels.All<ViewFamilyType>(doc).First(t => t.ViewFamily == ViewFamily.FloorPlan).Id, house.Level.Id);
        house.Plan.Scale = 50;

        // Wall center lines; the rooms start half a wall inside.
        const double right = 4000 + thickness, end = right + 2500 + thickness, top = 3000 + thickness;
        (double X1, double Y1, double X2, double Y2)[] lines =
            [(0, 0, end, 0), (end, 0, end, top), (end, top, 0, top), (0, top, 0, 0), (right, 0, right, top)];
        house.Walls = lines
            .Select(w => Wall.Create(
                doc, Line.CreateBound(Mm(w.X1, w.Y1), Mm(w.X2, w.Y2)), type.Id, house.Level.Id, 2800 / 304.8, 0, false, false))
            .ToList();
        doc.Regenerate();
        house.Bedroom = NewRoom(2100, "Quarto");
        house.Bathroom = NewRoom(right + 1350, "Banheiro");
        doc.Regenerate();
        house.Tags = new[] { house.Bedroom, house.Bathroom }
            .Select(r => doc.Create.NewRoomTag(new LinkElementId(r.Id), Flat(((LocationPoint)r.Location).Point), house.Plan.Id))
            .ToList();
        return house;

        Room NewRoom(double x, string name)
        {
            Room room = doc.Create.NewRoom(house.Level, new UV(x / 304.8, 1600 / 304.8));
            room.Name = name;
            return room;
        }
    });

    private static UV Flat(XYZ p) => new(p.X, p.Y);

    public static XYZ Mm(double x, double y, double z = 0) => new XYZ(x, y, z) / 304.8;
}
