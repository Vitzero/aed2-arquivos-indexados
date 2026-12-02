public sealed class HashAcessosPorProduto
{
    private sealed class Entrada
    {
        public readonly long ProdutoId;
        public readonly List<long> Enderecos = new List<long>();
        public readonly Entrada? Proxima;

        public Entrada(long produtoId, Entrada? proxima)
        {
            ProdutoId = produtoId;
            Proxima = proxima;
        }
    }

    private readonly Entrada?[] posicoes;
    public int QuantidadePosicoes => posicoes.Length;
    public int QuantidadeProdutos { get; private set; }
    public long QuantidadeAcessos { get; private set; }

    private HashAcessosPorProduto(int quantidadePosicoes)
    {
        posicoes = new Entrada?[quantidadePosicoes];
    }

    public static HashAcessosPorProduto Construir(string caminho)
    {
        using FileStream arquivo = File.OpenRead(caminho);
        long tamanho = arquivo.Length;
        if (tamanho % ArquivoAcessos.TamanhoRegistro != 0)
            throw new InvalidDataException("O arquivo contém um registro de acesso incompleto.");

        long quantidadeAcessos = tamanho / ArquivoAcessos.TamanhoRegistro;
        HashAcessosPorProduto hash = new HashAcessosPorProduto(CalcularQuantidadePosicoes(quantidadeAcessos));
        byte[] registro = new byte[ArquivoAcessos.TamanhoRegistro];

        while (arquivo.Position < tamanho)
        {
            long endereco = arquivo.Position;
            arquivo.ReadExactly(registro);
            hash.Adicionar(ArquivoAcessos.LerChaveProduto(registro), endereco);
        }

        return hash;
    }

    public IEnumerable<Acesso> BuscarAcessos(string caminho, long produtoId)
    {
        Entrada? entrada = BuscarEntrada(Posicao(produtoId), produtoId);
        return entrada == null ? Array.Empty<Acesso>() : ArquivoAcessos.LerNosEnderecos(caminho, entrada.Enderecos);
    }

    private void Adicionar(long produtoId, long endereco)
    {
        int posicao = Posicao(produtoId);
        Entrada? entrada = BuscarEntrada(posicao, produtoId);
        if (entrada == null)
        {
            // IDs diferentes que caem na mesma posição formam uma cadeia.
            entrada = new Entrada(produtoId, posicoes[posicao]);
            posicoes[posicao] = entrada;
            QuantidadeProdutos++;
        }

        // Eventos do mesmo produto compartilham a entrada e mantêm a ordem do arquivo.
        entrada.Enderecos.Add(endereco);
        QuantidadeAcessos++;
    }

    private Entrada? BuscarEntrada(int posicao, long produtoId)
    {
        for (Entrada? entrada = posicoes[posicao]; entrada != null; entrada = entrada.Proxima)
        {
            if (entrada.ProdutoId == produtoId)
                return entrada;
        }

        return null;
    }

    private int Posicao(long produtoId)
    {
        long resto = produtoId % posicoes.Length;
        return (int)(resto < 0 ? resto + posicoes.Length : resto);
    }

    private static int CalcularQuantidadePosicoes(long quantidadeAcessos)
    {
        // Teto de acessos / 0,75. Cada acesso pode pertencer a um produto distinto.
        long minimo = Math.Max(3, (4 * quantidadeAcessos + 2) / 3);
        for (long candidato = minimo; candidato <= Array.MaxLength; candidato++)
        {
            if (EhPrimo((int)candidato))
                return (int)candidato;
        }

        throw new InvalidDataException("A quantidade de acessos excede o tamanho de tabela suportado.");
    }

    private static bool EhPrimo(int numero)
    {
        for (int divisor = 2; divisor <= numero / divisor; divisor++)
        {
            if (numero % divisor == 0)
                return false;
        }

        return true;
    }
}
