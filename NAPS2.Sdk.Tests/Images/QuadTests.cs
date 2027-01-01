using Xunit;

namespace NAPS2.Sdk.Tests.Images;

public class QuadTests
{
    private const double A4_WIDTH = 210;
    private const double A4_HEIGHT = 297;

    private static readonly Quad Skewed = new(new(20, 10), new(90, 30), new(80, 120), new(5, 100));

    [Fact]
    public void MappingGoesThroughCorners()
    {
        var mapping = Skewed.GetMapping();

        AssertPoint(Skewed.TopLeft, mapping.Map(0, 0));
        AssertPoint(Skewed.TopRight, mapping.Map(1, 0));
        AssertPoint(Skewed.BottomRight, mapping.Map(1, 1));
        AssertPoint(Skewed.BottomLeft, mapping.Map(0, 1));
    }

    [Fact]
    public void MappingHasPerspective()
    {
        // The middle of a page is where its diagonals cross, however it's seen
        var middle = Skewed.GetMapping().Map(0.5, 0.5);

        var diagonal1 = Skewed.BottomRight - Skewed.TopLeft;
        var diagonal2 = Skewed.BottomLeft - Skewed.TopRight;
        Assert.Equal(0, diagonal1.Cross(middle - Skewed.TopLeft), 6);
        Assert.Equal(0, diagonal2.Cross(middle - Skewed.TopRight), 6);
    }

    [Fact]
    public void MappingOfRectangle()
    {
        var mapping = Quad.FromRect(10, 20, 110, 70).GetMapping();

        AssertPoint(new(35, 60), mapping.Map(0.25, 0.8));
    }

    [Fact]
    public void IsValid()
    {
        Assert.True(Skewed.IsValid(8));
        Assert.True(Quad.FromRect(0, 0, 100, 50).IsValid(8));
    }

    [Fact]
    public void IsNotValid()
    {
        // Counter-clockwise
        Assert.False(new Quad(Skewed.TopRight, Skewed.TopLeft, Skewed.BottomLeft, Skewed.BottomRight).IsValid(8));
        // Crossed sides
        Assert.False(new Quad(Skewed.TopLeft, Skewed.BottomRight, Skewed.TopRight, Skewed.BottomLeft).IsValid(8));
        // A dent
        Assert.False((Skewed with { BottomRight = new(40, 50) }).IsValid(8));
        // A nearly flat corner
        Assert.False((Skewed with { TopRight = new(51, 65) }).IsValid(8));
        // A side that's too short
        Assert.False(Quad.FromRect(0, 0, 100, 5).IsValid(8));
        Assert.False(Quad.FromRect(0, 0, 0, 0).IsValid(8));
        Assert.False((Skewed with { TopLeft = new(double.NaN, 0) }).IsValid(8));
    }

    [Fact]
    public void IsRectangle()
    {
        Assert.True(Quad.FromRect(10, 20, 110, 70).IsRectangle);
        Assert.False(Skewed.IsRectangle);
        // Turned upside down
        Assert.False(Quad.FromRect(110, 70, 10, 20).IsRectangle);
        Assert.False(Quad.FromRect(10, 20, 10, 70).IsRectangle);
    }

    [Fact]
    public void Bounds()
    {
        Assert.Equal(5, Skewed.Left);
        Assert.Equal(10, Skewed.Top);
        Assert.Equal(90, Skewed.Right);
        Assert.Equal(120, Skewed.Bottom);
    }

    [Fact]
    public void MoveCorner()
    {
        var moved = Skewed.Move(true, false, false, false, 5, -3, 100, 150);

        Assert.Equal(Skewed with { TopLeft = new(25, 7) }, moved);
    }

    [Fact]
    public void MoveCornerStaysInImage()
    {
        var moved = Skewed.Move(false, false, true, false, 50, 50, 100, 150);

        Assert.Equal(Skewed with { BottomRight = new(100, 150) }, moved);
    }

    [Fact]
    public void MoveSideKeepsDirection()
    {
        // The top left corner can only go up by 10, so the top right corner doesn't go any further either
        var moved = Skewed.Move(true, true, false, false, 0, -50, 100, 150);

        Assert.Equal(Skewed with { TopLeft = new(20, 0), TopRight = new(90, 20) }, moved);
    }

    [Fact]
    public void MoveAll()
    {
        var moved = Skewed.Move(true, true, true, true, 50, -4, 100, 150);

        Assert.Equal(new Quad(new(30, 6), new(100, 26), new(90, 116), new(15, 96)), moved);
    }

    [Fact]
    public void MoveFromOutsideOfImage()
    {
        var quad = Skewed with { TopLeft = new(-10, 10) };

        Assert.Equal(quad, quad.Move(true, false, false, false, -5, 0, 100, 150));
        Assert.Equal(Skewed with { TopLeft = new(-5, 10) }, quad.Move(true, false, false, false, 5, 0, 100, 150));
    }

    [Fact]
    public void AspectRatioWithoutPerspective()
    {
        // A page that lies crooked on a scanner, away from the middle
        var quad = Rotate(Quad.FromRect(100, 100, 500, 300), 0.3);

        Assert.Equal(2, quad.EstimateAspectRatio(2000, 3000), 6);
    }

    [Theory]
    // Seen straight from above
    [InlineData(0, 0, 0, 0.8)]
    // Tilted away from the camera, which makes the page look less high than it is
    [InlineData(0.5, 0, 0, 0.8)]
    [InlineData(-0.8, 0, 0.05, 0.8)]
    // Tilted sideways, which makes the page look less wide
    [InlineData(0, 0.6, 0, 0.8)]
    // Tilted both ways, for cameras with a narrow and a wide lens
    [InlineData(0.4, 0.3, 0.1, 0.8)]
    [InlineData(0.4, -0.3, -0.2, 0.6)]
    [InlineData(-0.3, 0.5, 0.1, 1.4)]
    public void AspectRatioWithPerspective(double tiltX, double tiltY, double turn, double focalLength)
    {
        var camera = new TestCamera(3000, 4000, focalLength);
        var quad = camera.Project(A4_WIDTH, A4_HEIGHT, tiltX, tiltY, turn);

        double ratio = quad.EstimateAspectRatio(3000, 4000);

        Assert.Equal(A4_WIDTH / A4_HEIGHT, ratio, 0.01);
    }

    [Theory]
    // When the page is only tilted one way, the focal length is a guess, so the result is less accurate if the camera
    // has a different lens
    [InlineData(0.5, 0, 0.6)]
    [InlineData(0.5, 0, 1.4)]
    [InlineData(0, 0.5, 1.4)]
    public void AspectRatioWithUnknownFocalLength(double tiltX, double tiltY, double focalLength)
    {
        var camera = new TestCamera(3000, 4000, focalLength);
        var quad = camera.Project(A4_WIDTH, A4_HEIGHT, tiltX, tiltY, 0);

        double ratio = quad.EstimateAspectRatio(3000, 4000);

        Assert.Equal(A4_WIDTH / A4_HEIGHT, ratio, 0.1 * A4_WIDTH / A4_HEIGHT);
        // It's still closer than the proportions that the page has on the photo
        double ratioOnPhoto = (quad.TopLength + quad.BottomLength) / (quad.LeftLength + quad.RightLength);
        Assert.True(Math.Abs(ratio - A4_WIDTH / A4_HEIGHT) < Math.Abs(ratioOnPhoto - A4_WIDTH / A4_HEIGHT));
    }

    [Fact]
    public void AspectRatioOfNonsense()
    {
        Assert.Equal(1, Quad.FromRect(0, 0, 0, 0).EstimateAspectRatio(100, 100));
        Assert.Equal(1, (Skewed with { TopLeft = new(double.NaN, 0) }).EstimateAspectRatio(100, 100));
    }

    [Fact]
    public void NaturalSizeOfRectangle()
    {
        Assert.Equal((300, 200), Quad.FromRect(50, 40, 350, 240).GetNaturalSize(1000, 1000));
    }

    [Fact]
    public void NaturalSizeWithPerspective()
    {
        var camera = new TestCamera(3000, 4000, 0.8);
        var quad = camera.Project(A4_WIDTH, A4_HEIGHT, 0.7, 0, 0);

        var (width, height) = quad.GetNaturalSize(3000, 4000);

        // The top of the page is the nearest to the camera, so it's the widest, and it keeps its pixels
        Assert.Equal((int) Math.Round(quad.TopLength), width);
        // The page looks a lot less high than it is
        Assert.True(quad.LeftLength < 0.8 * height);
        Assert.Equal(A4_WIDTH / A4_HEIGHT, width / (double) height, 0.01);
    }

    [Fact]
    public void NaturalSizeHasLimit()
    {
        // A strip that would be a lot longer if these were the real corners of a page
        var quad = new Quad(new(400, 500), new(600, 500), new(2000, 520), new(-1000, 520));

        var (width, height) = quad.GetNaturalSize(1000, 1000);

        Assert.Equal(3000, width);
        Assert.InRange(height, 4 * 1400, 4 * 1401);
    }

    [Fact]
    public void NaturalSizeOfNonsense()
    {
        Assert.Equal((1, 1), Quad.FromRect(0, 0, 0, 0).GetNaturalSize(100, 100));
        Assert.Equal((1, 1), (Skewed with { TopLeft = new(double.NaN, 0) }).GetNaturalSize(100, 100));
    }

    private static Quad Rotate(Quad quad, double angle)
    {
        QuadPoint Rotate(QuadPoint p) => new(
            p.X * Math.Cos(angle) - p.Y * Math.Sin(angle) + 700,
            p.X * Math.Sin(angle) + p.Y * Math.Cos(angle) + 200);
        return new Quad(Rotate(quad.TopLeft), Rotate(quad.TopRight), Rotate(quad.BottomRight),
            Rotate(quad.BottomLeft));
    }

    private static void AssertPoint(QuadPoint expected, QuadPoint actual)
    {
        Assert.Equal(expected.X, actual.X, 6);
        Assert.Equal(expected.Y, actual.Y, 6);
    }
}
