internal sealed class AcessosCriptografados : IDisposable
{
    private readonly FileStream trava;
    private string? caminhoTemporario;
    private string? senha;

    public string CaminhoPersistente { get; }
    public string CaminhoDados => caminhoTemporario ?? CaminhoPersistente;
    public bool Ativo => caminhoTemporario != null;

    public AcessosCriptografados(string pastaDados, Func<string> pedirSenha)
    {
        CaminhoPersistente = Path.Combine(pastaDados, "acessos.bin");
        // A trava acompanha a sessão para impedir gravações concorrentes da mesma base.
        trava = new FileStream(Path.Combine(pastaDados, ".acessos.lock"),
            FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        try
        {
            if (!File.Exists(CaminhoPersistente))
                return;

            bool cifrado;
            using (FileStream arquivo = File.OpenRead(CaminhoPersistente))
            {
                cifrado = CriptografiaAcessos.EstaCifrado(arquivo);
                if (!cifrado && arquivo.Length % ArquivoAcessos.TamanhoRegistro != 0)
                    throw new InvalidDataException("Formato inválido no arquivo de acessos.");
            }

            if (cifrado)
            {
                senha = pedirSenha();
                caminhoTemporario = Path.GetTempFileName();
                CriptografiaAcessos.Decifrar(CaminhoPersistente, caminhoTemporario, senha);
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Ativar(string novaSenha)
    {
        if (Ativo)
            return;

        string temporario = Path.GetTempFileName();
        try
        {
            File.Copy(CaminhoPersistente, temporario, overwrite: true);
            SalvarCifrado(temporario, novaSenha);
            senha = novaSenha;
            caminhoTemporario = temporario;
        }
        catch
        {
            File.Delete(temporario);
            throw;
        }
    }

    public void Desativar()
    {
        string? temporario = caminhoTemporario;
        if (temporario == null)
            return;

        SalvarVersao(destino => File.Copy(temporario, destino));
        caminhoTemporario = null;
        senha = null;
        File.Delete(temporario);
    }

    // As operações continuam trabalhando com o arquivo de registros de tamanho fixo.
    public bool Alterar(Func<bool> alterar)
    {
        if (caminhoTemporario == null)
            return alterar();

        try
        {
            bool mudou = alterar();
            if (mudou)
                SalvarCifrado(caminhoTemporario, senha!);
            return mudou;
        }
        catch
        {
            try
            {
                // Restaura a última versão gravada se a alteração ou a cifragem falhar.
                CriptografiaAcessos.Decifrar(CaminhoPersistente, caminhoTemporario, senha!);
            }
            catch (Exception erro) when (erro is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                throw new InvalidOperationException("Falha ao restaurar a base de acessos. Encerre esta sessão.", erro);
            }

            throw;
        }
    }

    private void SalvarCifrado(string caminhoDados, string senhaAtual)
    {
        SalvarVersao(destino => CriptografiaAcessos.Cifrar(caminhoDados, destino, senhaAtual));
    }

    private void SalvarVersao(Action<string> gravar)
    {
        string novoArquivo = $"{CaminhoPersistente}.{Guid.NewGuid():N}.tmp";
        try
        {
            gravar(novoArquivo);
            // Substitui a versão anterior só depois de gravar e fechar o novo arquivo.
            File.Move(novoArquivo, CaminhoPersistente, overwrite: true);
        }
        finally
        {
            File.Delete(novoArquivo);
        }
    }

    public void Dispose()
    {
        senha = null;
        try
        {
            if (caminhoTemporario != null)
                File.Delete(caminhoTemporario);
        }
        finally
        {
            trava.Dispose();
        }
    }
}
