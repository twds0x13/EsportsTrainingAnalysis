using System;

namespace EsportsTraining.Client.Networking
{
    public sealed class MutableAccessTokenProvider : IAccessTokenProvider
    {
        private string _token;

        public MutableAccessTokenProvider(string token = null)
        {
            _token = token;
        }

        public string GetAccessToken()
        {
            return _token;
        }

        public void SetAccessToken(string token)
        {
            _token = token;
        }
    }
}
