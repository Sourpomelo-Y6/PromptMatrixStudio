namespace PromptMatrixStudio.Models
{
    public class PartnerDialogue : TextVariantSet
    {
        public string PartnerId { get; set; }
        public string InteractionId { get; set; }
        public string ActionId { get; set; }
        public string ReactionId { get; set; }
    }
}
