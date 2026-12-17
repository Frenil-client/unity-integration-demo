using System.Runtime.CompilerServices;

// 부트스트랩의 시험 훅(임시 저장 폴더, 불러오기 대기 지점)과 내부 상태는 시험 어셈블리에만 연다.
[assembly: InternalsVisibleTo("LobbyDemo.Tests")]
[assembly: InternalsVisibleTo("LobbyDemo.PlayModeTests")]
