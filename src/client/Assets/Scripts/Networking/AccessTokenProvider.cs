using System;
using Newtonsoft.Json;

namespace EsportsTraining.Client.Networking
{
    public sealed class StaticAccessTokenProvider : IAccessTokenProvider
    {
        private readonly string _token;

        public StaticAccessTokenProvider(string token)
        {
            _token = token;
        }

        public string GetAccessToken()
        {
            return _token;
        }
    }
}
