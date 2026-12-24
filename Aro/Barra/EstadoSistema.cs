using System;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Aro.Nativo;

namespace Aro.Barra
{
    // Rede, volume e bateria para a barra de tarefas.
    // O Windows avisa quando mudam: nada anda a espreitar de tempos a tempos.
    public class EstadoSistema : IDisposable
    {
        public const int SemRede = 0;
        public const int Wifi = 1;
        public const int Cabo = 2;

        public int Rede = SemRede;
        public bool TemSom = false;
        public int Volume = 0;              // 0 a 100
        public bool Mudo = false;
        public bool TemBateria = false;
        public int Bateria = 100;           // 0 a 100
        public bool ACarregar = false;

        // Corre na thread da interface
        public event Action Mudou;

        private readonly Dispatcher interfaceUi;
        private IAudioEndpointVolume saida;
        private AvisoVolume avisoVolume;
        private bool pedido = false;




        //Constructor
        //------------------------------------------------------------------

        public EstadoSistema()
        {
            interfaceUi = Dispatcher.CurrentDispatcher;
            NetworkChange.NetworkAddressChanged += AoMudarRede;
            NetworkChange.NetworkAvailabilityChanged += AoMudarRede;
            LigarSom();
            LerRede();
            LerBateria();
        }




        // Metodos:
        //------------------------------------------------------------------

        // Volta a ler tudo o que pode ter mudado sem aviso (ex.: ligaste uns auscultadores)
        public void Atualizar()
        {
            LigarSom();
            LerBateria();
            Avisar();
        }

        public void LerBateria()
        {
            Win32.SYSTEM_POWER_STATUS e;
            if (Win32.GetSystemPowerStatus(out e) == false)
            {
                return;
            }
            // 128 = nao ha bateria; 255 = nao se sabe
            TemBateria = (e.BatteryFlag & 128) == 0 && e.BatteryFlag != 255 && e.BatteryLifePercent <= 100;
            Bateria = Math.Min((int)e.BatteryLifePercent, 100);
            ACarregar = e.ACLineStatus == 1;
        }

        private void AoMudarRede(object sender, EventArgs e)
        {
            // vem noutra thread e as vezes varias vezes seguidas
            interfaceUi.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                LerRede();
                Avisar();
            }));
        }

        // A rede que esta mesmo a ser usada e a que tem um router (gateway)
        private void LerRede()
        {
            int achada = SemRede;
            try
            {
                foreach (NetworkInterface i in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (i.OperationalStatus != OperationalStatus.Up || i.NetworkInterfaceType == NetworkInterfaceType.Loopback
                        || i.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                    {
                        continue;
                    }
                    if (i.GetIPProperties().GatewayAddresses.Count == 0)
                    {
                        continue;
                    }
                    if (i.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                    {
                        achada = Wifi;
                    }
                    else
                    {
                        achada = Cabo;
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "EstadoSistema.LerRede");
            }
            Rede = achada;
        }

        // Liga-se a saida de som predefinida e pede ao Windows para avisar quando o volume muda
        private void LigarSom()
        {
            DesligarSom();
            try
            {
                saida = Audio.AbrirSaida();
                TemSom = saida != null;
                if (saida == null)
                {
                    return;
                }
                avisoVolume = new AvisoVolume(AoMudarVolume);
                saida.RegisterControlChangeNotify(avisoVolume);
                LerVolume();
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "EstadoSistema.LigarSom");
                TemSom = false;
            }
        }

        private void DesligarSom()
        {
            if (saida == null)
            {
                return;
            }
            try
            {
                if (avisoVolume != null)
                {
                    saida.UnregisterControlChangeNotify(avisoVolume);
                }
                Marshal.ReleaseComObject(saida);
            }
            catch
            {
            }
            saida = null;
            avisoVolume = null;
        }

        private void LerVolume()
        {
            float nivel;
            bool mudo;
            if (saida != null && saida.GetMasterVolumeLevelScalar(out nivel) == 0 && saida.GetMute(out mudo) == 0)
            {
                Volume = (int)Math.Round(nivel * 100);
                Mudo = mudo;
            }
        }

        // Vem noutra thread, e muitas vezes seguidas quando se arrasta o volume
        private void AoMudarVolume()
        {
            if (pedido == true)
            {
                return;
            }
            pedido = true;
            interfaceUi.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                pedido = false;
                try
                {
                    LerVolume();
                }
                catch (Exception ex)
                {
                    Registo.Erro(ex, "EstadoSistema.LerVolume");
                }
                Avisar();
            }));
        }

        private void Avisar()
        {
            if (Mudou != null)
            {
                Mudou();
            }
        }

        public void Dispose()
        {
            NetworkChange.NetworkAddressChanged -= AoMudarRede;
            NetworkChange.NetworkAvailabilityChanged -= AoMudarRede;
            DesligarSom();
        }




        //Icones e textos
        //------------------------------------------------------------------

        public string GlifoRede
        {
            get
            {
                if (Rede == Wifi)
                {
                    return "\uE701";
                }
                else if (Rede == Cabo)
                {
                    return "\uE839";
                }
                return "\uF384";
            }
        }

        public string TextoRede
        {
            get
            {
                if (Rede == Wifi)
                {
                    return "Wi-Fi";
                }
                else if (Rede == Cabo)
                {
                    return "Ethernet";
                }
                return "Sem rede";
            }
        }

        public string GlifoVolume
        {
            get
            {
                if (TemSom == false || Mudo == true)
                {
                    return "\uE74F";
                }
                else if (Volume == 0)
                {
                    return "\uE992";
                }
                else if (Volume < 34)
                {
                    return "\uE993";
                }
                else if (Volume < 67)
                {
                    return "\uE994";
                }
                return "\uE995";
            }
        }

        public string TextoVolume
        {
            get
            {
                if (TemSom == false)
                {
                    return "Sem som";
                }
                return Mudo ? "Som desligado" : "Volume " + Volume + "%";
            }
        }

        public string GlifoBateria
        {
            get
            {
                // a fonte tem 11 desenhos, de 0 a 10 (os ultimos nao estao seguidos)
                int nivel = Util.Limitar((int)Math.Round(Bateria / 10.0), 0, 10);
                if (ACarregar == true)
                {
                    if (nivel == 10)
                    {
                        return "\uEA93";
                    }
                    return nivel == 9 ? "\uE83E" : ((char)(0xE85A + nivel)).ToString();
                }
                return nivel == 10 ? "\uE83F" : ((char)(0xE850 + nivel)).ToString();
            }
        }

        public string TextoBateria
        {
            get { return "Bateria " + Bateria + "%" + (ACarregar ? " (ligada à corrente)" : ""); }
        }
    }

    // O Windows chama OnNotify quando o volume muda (numa thread dele)
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public class AvisoVolume : IAudioEndpointVolumeCallback
    {
        private readonly Action aoMudar;

        public AvisoVolume(Action aoMudar)
        {
            this.aoMudar = aoMudar;
        }

        public int OnNotify(IntPtr dados)
        {
            aoMudar();
            return 0;
        }
    }
}
