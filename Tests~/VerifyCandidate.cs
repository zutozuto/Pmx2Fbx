using System;
using System.IO;
using UnityEngine;
using UnityEditor;
using PMX2FBX;

public static class VerifyCandidate
{
    public static void Run()
    {
        Debug.Log("CHECK_VERSION "+Application.unityVersion+" has SDK: "+(ModelConversion.Descriptor!=null));
        Pmx2FbxRegression.Run();
        Pmx2FbxSampleChecks.Run();
        Debug.Log("ALL_PASSED "+Application.unityVersion);
    }
}
