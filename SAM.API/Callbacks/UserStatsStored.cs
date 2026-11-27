namespace SAM.API.Callbacks
{
    public class UserStatsStored : Callback<Types.UserStatsStored>
    {
        public override int Id => 1102;
        public override bool IsServer => false;
    }
}
