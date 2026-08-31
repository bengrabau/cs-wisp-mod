using System;
using UnityEngine;

namespace WispMod
{
    /// <summary>
    /// Thin logging wrapper. Output lands in output_log.txt and in ModTools' console.
    /// </summary>
    internal static class Log
    {
        private const string Prefix = "[WISP] ";

        internal static void Info(string message)
        {
            Debug.Log(Prefix + message);
        }

        internal static void Warn(string message)
        {
            Debug.LogWarning(Prefix + message);
        }

        internal static void Error(string message)
        {
            Debug.LogError(Prefix + message);
        }

        internal static void Exception(string context, Exception e)
        {
            Debug.LogError(Prefix + context);
            Debug.LogException(e);
        }
    }
}
