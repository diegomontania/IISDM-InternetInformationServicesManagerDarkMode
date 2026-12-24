using System;
using System.IO;
using System.Text;

namespace IisDark.Launcher
{
    internal static class PeInspector
    {
        internal const ushort MachineAmd64 = 0x8664;
        private const ushort DosMagic = 0x5A4D;
        private const uint PeSignature = 0x00004550;

        internal static bool IsAmd64(string path, out string error)
        {
            ushort machine;
            if (!TryReadMachine(path, out machine, out error))
            {
                return false;
            }

            if (machine != MachineAmd64)
            {
                error = "Máquina PE inesperada: 0x" + machine.ToString("X4") + " (esperado 0x8664).";
                return false;
            }

            error = null;
            return true;
        }

        internal static bool TryReadMachine(string path, out ushort machine, out string error)
        {
            machine = 0;
            error = null;
            try
            {
                if (string.IsNullOrEmpty(path))
                {
                    error = "Caminho vazio.";
                    return false;
                }

                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (BinaryReader reader = new BinaryReader(stream, Encoding.UTF8, true))
                {
                    if (stream.Length < 64)
                    {
                        error = "Arquivo menor que um cabeçalho DOS.";
                        return false;
                    }

                    stream.Position = 0;
                    if (reader.ReadUInt16() != DosMagic)
                    {
                        error = "Assinatura MZ ausente.";
                        return false;
                    }

                    stream.Position = 0x3C;
                    int peOffset = reader.ReadInt32();
                    if (peOffset < 0 || peOffset > stream.Length - 24)
                    {
                        error = "Deslocamento do cabeçalho PE inválido.";
                        return false;
                    }

                    stream.Position = peOffset;
                    if (reader.ReadUInt32() != PeSignature)
                    {
                        error = "Assinatura PE ausente.";
                        return false;
                    }

                    stream.Position = peOffset + 4;
                    machine = reader.ReadUInt16();
                    return true;
                }
            }
            catch (Exception exception)
            {
                error = "Falha ao ler cabeçalho PE: " + exception.Message;
                return false;
            }
        }
    }
}
