using System.Buffers.Binary;

public sealed class ArvoreBProdutos
{
    public const int TamanhoPagina = 17 * ArquivoProdutos.TamanhoRegistro;
    private const int Cabecalho = 8;
    private const int TamanhoEntrada = 2 * sizeof(long);
    private const int TamanhoReferencia = 8;

    // Cabeçalho + (2t - 1) entradas + 2t referências precisa caber na página lógica.
    public const int GrauMinimo = (TamanhoPagina - Cabecalho + TamanhoEntrada)
        / (2 * (TamanhoEntrada + TamanhoReferencia));
    public const int MaximoChaves = 2 * GrauMinimo - 1;
    public const int MaximoFilhos = 2 * GrauMinimo;

    private readonly struct Entrada
    {
        public readonly long Id;
        public readonly long Endereco;

        public Entrada(long id, long endereco)
        {
            Id = id;
            Endereco = endereco;
        }
    }

    private sealed class No
    {
        public readonly Entrada[] Entradas = new Entrada[MaximoChaves];
        public readonly No?[]? Filhos;
        public int Quantidade;

        public No(bool folha)
        {
            Filhos = folha ? null : new No?[MaximoFilhos];
        }
    }

    private No raiz = new No(folha: true);
    public long QuantidadeProdutos { get; private set; }

    public static ArvoreBProdutos Construir(string caminho)
    {
        using FileStream arquivo = File.OpenRead(caminho);
        long tamanho = arquivo.Length;
        if (tamanho % ArquivoProdutos.TamanhoRegistro != 0)
            throw new InvalidDataException("O arquivo contém um registro de produto incompleto.");

        ArvoreBProdutos arvore = new ArvoreBProdutos();
        byte[] registro = new byte[ArquivoProdutos.TamanhoRegistro];
        long idAnterior = 0;

        while (arquivo.Position < tamanho)
        {
            long endereco = arquivo.Position;
            arquivo.ReadExactly(registro);
            long id = BinaryPrimitives.ReadInt64LittleEndian(registro);
            if (registro[^1] != (byte)'\n' || (endereco > 0 && id < idAnterior))
                throw new InvalidDataException("O arquivo de produtos precisa ter registros válidos e IDs ordenados.");

            // Segue a regra da importação de conservar o primeiro registro de cada ID.
            if (endereco > 0 && id == idAnterior)
                continue;

            arvore.Inserir(new Entrada(id, endereco));
            idAnterior = id;
        }

        return arvore;
    }

    public long? BuscarEndereco(long id)
    {
        No? no = raiz;
        while (no != null)
        {
            int posicao = LocalizarPosicao(no, id);
            if (posicao < no.Quantidade && no.Entradas[posicao].Id == id)
                return no.Entradas[posicao].Endereco;

            no = no.Filhos?[posicao];
        }

        return null;
    }

    public Produto? BuscarProduto(string caminho, long id)
    {
        long? endereco = BuscarEndereco(id);
        return endereco.HasValue ? ArquivoProdutos.LerNoEndereco(caminho, endereco.Value) : null;
    }

    // Retorna a posição da chave ou a posição em que ela entraria no nó.
    private static int LocalizarPosicao(No no, long id)
    {
        int inicio = 0;
        int fim = no.Quantidade - 1;
        while (inicio <= fim)
        {
            int meio = inicio + (fim - inicio) / 2;
            long chave = no.Entradas[meio].Id;
            if (chave == id)
                return meio;
            if (chave < id)
                inicio = meio + 1;
            else
                fim = meio - 1;
        }

        return inicio;
    }

    private void Inserir(Entrada entrada)
    {
        if (raiz.Quantidade == MaximoChaves)
        {
            No novaRaiz = new No(folha: false);
            novaRaiz.Filhos![0] = raiz;
            DividirFilho(novaRaiz, 0);
            raiz = novaRaiz;
        }

        No no = raiz;
        while (no.Filhos != null)
        {
            int posicao = LocalizarPosicao(no, entrada.Id);
            if (no.Filhos[posicao]!.Quantidade == MaximoChaves)
            {
                // Divide antes de descer. A chave promovida decide qual metade seguir.
                DividirFilho(no, posicao);
                if (entrada.Id > no.Entradas[posicao].Id)
                    posicao++;
            }

            no = no.Filhos[posicao]!;
        }

        int destino = LocalizarPosicao(no, entrada.Id);
        Array.Copy(no.Entradas, destino, no.Entradas, destino + 1, no.Quantidade - destino);
        no.Entradas[destino] = entrada;
        no.Quantidade++;
        QuantidadeProdutos++;
    }

    private static void DividirFilho(No pai, int posicao)
    {
        No?[] filhosDoPai = pai.Filhos!;
        No esquerdo = filhosDoPai[posicao]!;
        No direito = new No(folha: esquerdo.Filhos == null);
        Entrada mediana = esquerdo.Entradas[GrauMinimo - 1];

        direito.Quantidade = GrauMinimo - 1;
        Array.Copy(esquerdo.Entradas, GrauMinimo, direito.Entradas, 0, direito.Quantidade);
        if (esquerdo.Filhos != null)
        {
            Array.Copy(esquerdo.Filhos, GrauMinimo, direito.Filhos!, 0, GrauMinimo);
            Array.Clear(esquerdo.Filhos, GrauMinimo, GrauMinimo);
        }
        esquerdo.Quantidade = GrauMinimo - 1;

        Array.Copy(pai.Entradas, posicao, pai.Entradas, posicao + 1, pai.Quantidade - posicao);
        Array.Copy(filhosDoPai, posicao + 1, filhosDoPai, posicao + 2, pai.Quantidade - posicao);
        pai.Entradas[posicao] = mediana;
        filhosDoPai[posicao + 1] = direito;
        pai.Quantidade++;
    }
}
