namespace SavePoint.Entities.Games
{
    /// <summary>A PlayStation title id known for a catalogue game; used to match imported library rows.</summary>
    public class GamePsnTitle
    {
        public Guid GameId { get; set; }
        public Game Game { get; set; } = null!;

        public string TitleId { get; set; } = string.Empty;
    }
}
