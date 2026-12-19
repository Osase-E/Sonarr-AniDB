using NzbDrone.Common.Exceptions;

namespace NzbDrone.Core.MetadataSource.AniDb
{
    public class AniDbException : NzbDroneException
    {
        public AniDbException(string message, params object[] args)
            : base(message, args)
        {
        }

        public AniDbException(string message, System.Exception innerException, params object[] args)
            : base(message, innerException, args)
        {
        }
    }
}
