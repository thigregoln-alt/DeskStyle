using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Aro.Nativo
{
    // Compila o shader do vidro (HLSL) quando o programa abre.
    // Usa o d3dcompiler_47.dll, que ja vem com o Windows 10/11,
    // por isso nao e preciso instalar o Windows SDK nem o fxc.exe.
    public static class CompiladorShader
    {
        [DllImport("d3dcompiler_47.dll", CallingConvention = CallingConvention.Winapi)]
        private static extern int D3DCompile(
            byte[] pSrcData,
            UIntPtr SrcDataSize,
            [MarshalAs(UnmanagedType.LPStr)] string pSourceName,
            IntPtr pDefines,
            IntPtr pInclude,
            [MarshalAs(UnmanagedType.LPStr)] string pEntrypoint,
            [MarshalAs(UnmanagedType.LPStr)] string pTarget,
            uint Flags1,
            uint Flags2,
            out IntPtr ppCode,
            out IntPtr ppErrorMsgs);

        private const uint D3DCOMPILE_OPTIMIZATION_LEVEL3 = 1 << 15;

        public static byte[] Compilar(string codigo, string entrada, string alvo)
        {
            byte[] fonte = Encoding.ASCII.GetBytes(codigo);
            IntPtr resultado;
            IntPtr erros;
            int hr = D3DCompile(fonte, new UIntPtr((uint)fonte.Length), "Vidro.hlsl", IntPtr.Zero, IntPtr.Zero,
                entrada, alvo, D3DCOMPILE_OPTIMIZATION_LEVEL3, 0, out resultado, out erros);

            try
            {
                if (hr < 0 || resultado == IntPtr.Zero)
                {
                    string mensagem = "codigo 0x" + hr.ToString("X8");
                    if (erros != IntPtr.Zero)
                    {
                        mensagem = Encoding.ASCII.GetString(LerBlob(erros));
                    }
                    throw new Exception("O shader do vidro nao compilou: " + mensagem);
                }
                return LerBlob(resultado);
            }
            finally
            {
                if (resultado != IntPtr.Zero)
                {
                    Marshal.Release(resultado);
                }
                if (erros != IntPtr.Zero)
                {
                    Marshal.Release(erros);
                }
            }
        }

        // ID3DBlob: posicao 3 da tabela = GetBufferPointer, posicao 4 = GetBufferSize
        private static unsafe byte[] LerBlob(IntPtr blob)
        {
            IntPtr* tabela = *(IntPtr**)blob;
            delegate* unmanaged[Stdcall]<IntPtr, IntPtr> obterPonteiro = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr>)tabela[3];
            delegate* unmanaged[Stdcall]<IntPtr, UIntPtr> obterTamanho = (delegate* unmanaged[Stdcall]<IntPtr, UIntPtr>)tabela[4];
            IntPtr dados = obterPonteiro(blob);
            int tamanho = (int)obterTamanho(blob).ToUInt64();
            byte[] bytes = new byte[tamanho];
            Marshal.Copy(dados, bytes, 0, tamanho);
            return bytes;
        }
    }
}
