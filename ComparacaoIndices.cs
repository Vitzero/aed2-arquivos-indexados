using System.Diagnostics;

internal static class ComparacaoIndices
{
    private const int Repeticoes = 5;

    public static void Produtos(string caminhoDados, string caminhoIndice, ArvoreBProdutos arvore, long[] ids)
    {
        Console.WriteLine("ID do produto | Índice parcial (ms) | Árvore B (ms) | Resultado");
        foreach (long id in ids)
        {
            Produto? emDisco = IndiceProdutos.BuscarPorId(caminhoDados, caminhoIndice, id);
            Produto? emArvore = arvore.BuscarProduto(caminhoDados, id);
            if (!MesmoProduto(emDisco, emArvore))
                throw new InvalidDataException($"As buscas pelo produto {id} devolveram resultados diferentes.");

            var (tempoParcial, tempoArvore) = MedirPar(
                () => IndiceProdutos.BuscarPorId(caminhoDados, caminhoIndice, id),
                () => arvore.BuscarProduto(caminhoDados, id));
            string resultado = emDisco == null ? "Ausente" : "Encontrado";
            Console.WriteLine($"{id,13} | {tempoParcial,19:F4} | {tempoArvore,13:F4} | {resultado}");
        }
    }

    public static void Acessos(string caminhoDados, HashAcessosPorProduto hash, long[] ids)
    {
        Console.WriteLine("ID do produto | Varredura (ms) | Hash (ms) | Acessos");
        foreach (long id in ids)
        {
            long total = ConferirAcessos(
                ArquivoAcessos.BuscarPorProduto(caminhoDados, id),
                hash.BuscarAcessos(caminhoDados, id), id);

            // LongCount consome toda a consulta. O cronômetro inclui a leitura dos registros.
            var (tempoVarredura, tempoHash) = MedirPar(
                () => ArquivoAcessos.BuscarPorProduto(caminhoDados, id).LongCount(),
                () => hash.BuscarAcessos(caminhoDados, id).LongCount());
            Console.WriteLine($"{id,13} | {tempoVarredura,14:F4} | {tempoHash,9:F4} | {total}");
        }
    }

    private static (double, double) MedirPar(Action primeira, Action segunda)
    {
        double[] temposPrimeira = new double[Repeticoes];
        double[] temposSegunda = new double[Repeticoes];
        for (int repeticao = 0; repeticao < Repeticoes; repeticao++)
        {
            if (repeticao % 2 == 0)
            {
                temposPrimeira[repeticao] = Medir(primeira);
                temposSegunda[repeticao] = Medir(segunda);
            }
            else
            {
                temposSegunda[repeticao] = Medir(segunda);
                temposPrimeira[repeticao] = Medir(primeira);
            }
        }

        Array.Sort(temposPrimeira);
        Array.Sort(temposSegunda);
        return (temposPrimeira[Repeticoes / 2], temposSegunda[Repeticoes / 2]);
    }

    private static double Medir(Action consulta)
    {
        long inicio = Stopwatch.GetTimestamp();
        consulta();
        return Stopwatch.GetElapsedTime(inicio).TotalMilliseconds;
    }

    private static bool MesmoProduto(Produto? a, Produto? b)
    {
        if (a == null || b == null)
            return a == b;

        return a.Id == b.Id && a.Categoria == b.Categoria && a.Marca == b.Marca && a.Preco == b.Preco;
    }

    private static long ConferirAcessos(IEnumerable<Acesso> varredura, IEnumerable<Acesso> pelaHash, long produtoId)
    {
        using IEnumerator<Acesso> emDisco = varredura.GetEnumerator();
        using IEnumerator<Acesso> encontrados = pelaHash.GetEnumerator();
        long total = 0;
        while (emDisco.MoveNext())
        {
            if (!encontrados.MoveNext() || !MesmoAcesso(emDisco.Current, encontrados.Current))
                throw new InvalidDataException($"As buscas pelos acessos do produto {produtoId} devolveram registros diferentes.");
            total++;
        }

        if (encontrados.MoveNext())
            throw new InvalidDataException($"A hash devolveu acessos a mais para o produto {produtoId}.");

        return total;
    }

    private static bool MesmoAcesso(Acesso a, Acesso b)
    {
        return a.Id == b.Id && a.ProdutoId == b.ProdutoId && a.UsuarioId == b.UsuarioId
            && a.TipoEvento == b.TipoEvento && a.DataHora == b.DataHora;
    }
}
