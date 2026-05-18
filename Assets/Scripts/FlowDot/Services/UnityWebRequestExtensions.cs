using System.Threading.Tasks;
using UnityEngine.Networking;

namespace FlowDot.VR.Services
{
    /// <summary>
    /// Bridges UnityWebRequest's coroutine-style API to Task. Used by every
    /// async network call in the FlowDot stack.
    /// </summary>
    public static class UnityWebRequestExtensions
    {
        public static Task<UnityWebRequest> SendAsTask(this UnityWebRequest req)
        {
            var tcs = new TaskCompletionSource<UnityWebRequest>();
            UnityWebRequestAsyncOperation op = req.SendWebRequest();
            op.completed += _ => tcs.TrySetResult(req);
            return tcs.Task;
        }
    }
}
