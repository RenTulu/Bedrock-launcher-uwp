namespace BedrockLauncher.Models
{
    public sealed class FoundFile
    {
        public string Name { get; set; }
        public string Path { get; set; }
        public string Source { get; set; }
        public string Token { get; set; }

        public string Subtitle
        {
            get { return Source + "  ·  " + Path; }
        }
    }
}
