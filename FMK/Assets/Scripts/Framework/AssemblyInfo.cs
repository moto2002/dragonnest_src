using System.Runtime.CompilerServices;

// P6-3b asmdef 拆分：GameUI 程序集的测试需要访问 Runtime 的 internal 成员
// （如 XBattleFeedbackUI.SkillSlotClicker internal 嵌套类，原同在 Assembly-CSharp）。
[assembly: InternalsVisibleTo("GameUI")]
