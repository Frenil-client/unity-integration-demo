namespace LobbyDemo.Domain
{
    /// <summary>
    /// 상태를 저장할 수 있는 난수 생성기(xorshift32). System.Random은 내부 상태를 꺼낼 수 없어
    /// 저장 뒤 이어지는 강화 결과를 같게 만들 수 없다. 상태 값 하나가 곧 저장 데이터다.
    /// 알고리즘을 바꾸면 같은 상태에서 다른 결과가 나오므로 저장 형식 버전을 올린다.
    /// </summary>
    public sealed class XorShift32
    {
        public XorShift32(uint state)
        {
            // xorshift는 0에서 빠져나오지 못한다. 0은 쓰지 않는 값이라 저장 검증에도 쓴다.
            State = state == 0 ? 1u : state;
        }

        public uint State { get; private set; }

        public uint NextUInt()
        {
            uint x = State;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            State = x;
            return x;
        }

        /// <summary>[min, maxExclusive) 범위의 정수. 데모용이라 나머지 편향은 무시한다.</summary>
        public int Next(int min, int maxExclusive) => min + (int)(NextUInt() % (uint)(maxExclusive - min));

        public int Next(int maxExclusive) => Next(0, maxExclusive);
    }
}
