namespace WeChatWASM
{
    // Unity 2021.3.30f1: 与 Shared (2022.3.61f1) 逻辑一致，委托实现。
    internal sealed class LibraryCommentNonArm64Il2CppPatch_Unity2021_3_30f1 : IGradlePatch
    {
        private readonly LibraryCommentNonArm64Il2CppPatch _inner = new LibraryCommentNonArm64Il2CppPatch();
        public string Name => "LibraryCommentNonArm64Il2Cpp_Unity2021_3_30f1";
        public string Apply(string content, GradlePatchContext ctx) => _inner.Apply(content, ctx);
        public string Verify(string content, GradlePatchContext ctx) => _inner.Verify(content, ctx);
    }
}
