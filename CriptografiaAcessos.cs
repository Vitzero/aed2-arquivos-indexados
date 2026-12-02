using System.Buffers.Binary;
using System.Security.Cryptography;

internal static class CriptografiaAcessos
{
    // A assinatura também identifica a versão do formato. O último byte distingue o
    // cabeçalho de um ID positivo do arquivo binário original.
    private static readonly byte[] Assinatura = [0x41, 0x45, 0x44, 0x32, 0x41, 0x45, 0x53, 0x81];
    private const int TamanhoAssinatura = 8;
    private const int TamanhoSal = 16;
    private const int TamanhoCabecalho = TamanhoAssinatura + TamanhoSal + sizeof(long);
    private const int TamanhoNonce = 12;
    private const int TamanhoEtiqueta = 16;
    private const int TamanhoBloco = 64 * 1024;
    private const int IteracoesPbkdf2 = 600_000;

    public static bool EstaCifrado(FileStream arquivo)
    {
        Span<byte> inicio = stackalloc byte[TamanhoAssinatura];
        return arquivo.ReadAtLeast(inicio, inicio.Length, throwOnEndOfStream: false) == inicio.Length
            && inicio.SequenceEqual(Assinatura);
    }

    public static void Cifrar(string origem, string destino, string senha)
    {
        using FileStream entrada = File.OpenRead(origem);
        long tamanho = entrada.Length;
        ValidarTamanhoBinario(tamanho);

        // Cabeçalho e número do bloco fazem parte dos dados autenticados pelo GCM.
        byte[] contexto = new byte[TamanhoCabecalho + sizeof(long)];
        Span<byte> cabecalho = contexto.AsSpan(0, TamanhoCabecalho);
        Assinatura.CopyTo(cabecalho);
        RandomNumberGenerator.Fill(cabecalho.Slice(TamanhoAssinatura, TamanhoSal));
        BinaryPrimitives.WriteInt64LittleEndian(cabecalho[(TamanhoAssinatura + TamanhoSal)..], tamanho);

        using AesGcm aes = CriarAes(senha, cabecalho);
        using FileStream saida = new FileStream(destino, FileMode.CreateNew, FileAccess.Write);
        saida.Write(cabecalho);

        byte[] dados = new byte[TamanhoBloco];
        byte[] cifrados = new byte[TamanhoBloco];
        Span<byte> nonce = stackalloc byte[TamanhoNonce];
        Span<byte> etiqueta = stackalloc byte[TamanhoEtiqueta];
        try
        {
            long restantes = tamanho;
            // A base vazia também tem um bloco, para autenticar o cabeçalho e a senha.
            for (long bloco = 0; bloco < QuantidadeBlocos(tamanho); bloco++)
            {
                int quantidade = (int)Math.Min(restantes, TamanhoBloco);
                Span<byte> texto = dados.AsSpan(0, quantidade);
                Span<byte> cifra = cifrados.AsSpan(0, quantidade);
                entrada.ReadExactly(texto);
                RandomNumberGenerator.Fill(nonce);
                BinaryPrimitives.WriteInt64LittleEndian(contexto.AsSpan(TamanhoCabecalho), bloco);
                aes.Encrypt(nonce, texto, cifra, etiqueta, contexto);
                saida.Write(nonce);
                saida.Write(cifra);
                saida.Write(etiqueta);
                restantes -= quantidade;
            }

            saida.Flush(flushToDisk: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dados);
        }
    }

    public static void Decifrar(string origem, string destino, string senha)
    {
        using FileStream entrada = File.OpenRead(origem);
        byte[] contexto = new byte[TamanhoCabecalho + sizeof(long)];
        Span<byte> cabecalho = contexto.AsSpan(0, TamanhoCabecalho);
        entrada.ReadExactly(cabecalho);
        if (!cabecalho[..TamanhoAssinatura].SequenceEqual(Assinatura))
            throw new InvalidDataException("Cabeçalho de criptografia inválido.");

        long tamanho = BinaryPrimitives.ReadInt64LittleEndian(cabecalho[(TamanhoAssinatura + TamanhoSal)..]);
        ValidarTamanhoBinario(tamanho);
        long blocos = QuantidadeBlocos(tamanho);
        long tamanhoDepoisDoCabecalho = entrada.Length - TamanhoCabecalho;
        if (tamanho > tamanhoDepoisDoCabecalho
            || tamanhoDepoisDoCabecalho - tamanho != blocos * (TamanhoNonce + TamanhoEtiqueta))
            throw new InvalidDataException("O tamanho do arquivo cifrado não corresponde ao cabeçalho.");

        using AesGcm aes = CriarAes(senha, cabecalho);
        using FileStream saida = File.Create(destino);
        byte[] dados = new byte[TamanhoBloco];
        byte[] cifrados = new byte[TamanhoBloco];
        Span<byte> nonce = stackalloc byte[TamanhoNonce];
        Span<byte> etiqueta = stackalloc byte[TamanhoEtiqueta];
        try
        {
            long restantes = tamanho;
            for (long bloco = 0; bloco < blocos; bloco++)
            {
                int quantidade = (int)Math.Min(restantes, TamanhoBloco);
                Span<byte> texto = dados.AsSpan(0, quantidade);
                Span<byte> cifra = cifrados.AsSpan(0, quantidade);
                entrada.ReadExactly(nonce);
                entrada.ReadExactly(cifra);
                entrada.ReadExactly(etiqueta);
                BinaryPrimitives.WriteInt64LittleEndian(contexto.AsSpan(TamanhoCabecalho), bloco);
                aes.Decrypt(nonce, cifra, etiqueta, texto, contexto);
                saida.Write(texto);
                restantes -= quantidade;
            }
        }
        catch (AuthenticationTagMismatchException erro)
        {
            throw new InvalidDataException("Senha incorreta ou arquivo de acessos adulterado.", erro);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dados);
        }
    }

    private static AesGcm CriarAes(string senha, ReadOnlySpan<byte> cabecalho)
    {
        ReadOnlySpan<byte> sal = cabecalho.Slice(TamanhoAssinatura, TamanhoSal);
        Span<byte> chave = stackalloc byte[32];
        try
        {
            Rfc2898DeriveBytes.Pbkdf2(senha.AsSpan(), sal, chave, IteracoesPbkdf2, HashAlgorithmName.SHA256);
            return new AesGcm(chave, TamanhoEtiqueta);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(chave);
        }
    }

    private static long QuantidadeBlocos(long tamanho) => tamanho == 0 ? 1 : 1 + (tamanho - 1) / TamanhoBloco;

    private static void ValidarTamanhoBinario(long tamanho)
    {
        if (tamanho < 0 || tamanho % ArquivoAcessos.TamanhoRegistro != 0)
            throw new InvalidDataException("O tamanho binário dos acessos é inválido.");
    }
}
