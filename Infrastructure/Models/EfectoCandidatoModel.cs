using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace Nesto.Infrastructure.Models
{
    /// <summary>
    /// NestoAPI#332: efecto candidato a remesa (EfectoCandidatoDTO del API). Seleccionado se
    /// inicializa con la preselección del servidor y el usuario lo marca/desmarca; notifica
    /// para refrescar el importe seleccionado y el CanExecute de crear la remesa.
    /// </summary>
    public class EfectoCandidatoModel : INotifyPropertyChanged
    {
        public int Id { get; set; }
        public string Cliente { get; set; }
        public string Contacto { get; set; }
        public string Documento { get; set; }
        public string Efecto { get; set; }
        public DateTime Fecha { get; set; }
        public DateTime? Vencimiento { get; set; }
        public string Ccc { get; set; }
        public bool Preseleccionado { get; set; }
        public string Motivo { get; set; }

        /// <summary>
        /// Fallo 20/08/26 (NestoAPI): true = la retención es del gating de entrega (envío sin
        /// confirmar o incidentado) y el usuario puede forzar el efecto marcándolo — viaja al
        /// servidor en EfectosForzados. IBAN roto, estado bloqueado o DEVUELTO no son forzables.
        /// </summary>
        public bool Forzable { get; set; }

        // ImportePendiente y ClienteConNegativos notifican porque se actualizan EN SITIO cuando
        // el usuario liquida efectos en el Extracto de Cliente (EfectosLiquidadosEvent): el grid
        // debe reflejar el nuevo importe y quitar el naranja sin recargar toda la lista.
        private decimal _importePendiente;
        public decimal ImportePendiente
        {
            get => _importePendiente;
            set
            {
                if (_importePendiente != value)
                {
                    _importePendiente = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ImportePendiente)));
                }
            }
        }

        private bool _clienteConNegativos;
        public bool ClienteConNegativos
        {
            get => _clienteConNegativos;
            set
            {
                if (_clienteConNegativos != value)
                {
                    _clienteConNegativos = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ClienteConNegativos)));
                }
            }
        }

        private bool _seleccionado;
        public bool Seleccionado
        {
            get => _seleccionado;
            set
            {
                if (_seleccionado != value)
                {
                    _seleccionado = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Seleccionado)));
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SenalarAccion)));
                }
            }
        }

        /// <summary>
        /// Sugerencia 1553 (Administración, aprobada por Carlos 02/12/26): el color del «Riesgo» y del «Qué hacer»
        /// (Llamar / WhatsApp) solo se enseña en los recibos que van en la remesa del día. Uno sin «Incluir»
        /// (retenido por la API o desmarcado a mano) sigue enseñando el % y el texto, pero en gris y sin fondo.
        /// Se notifica con Seleccionado para que la rejilla cambie al marcar o desmarcar sin recargar.
        /// </summary>
        public bool SenalarAccion => Seleccionado;

        // NestoAPI#896 (27/11/26): riesgo de devolución del recibo, solo para quien la API deja
        // verlo (Dirección e Informática). Llega DESPUÉS de cargar los candidatos, así que notifica.
        // Es solo informativo: no cambia ni la preselección ni lo que se remesa.
        private double? _probabilidadDevolucion;
        /// <summary>Probabilidad de devolución (0-1); null = sin dato. La columna «Riesgo» ordena por ella.</summary>
        public double? ProbabilidadDevolucion
        {
            get => _probabilidadDevolucion;
            set
            {
                if (_probabilidadDevolucion != value)
                {
                    _probabilidadDevolucion = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ProbabilidadDevolucion)));
                }
            }
        }

        private string _riesgoTexto;
        /// <summary>El porcentaje con un decimal («23,7 %»); null sin dato.</summary>
        public string RiesgoTexto
        {
            get => _riesgoTexto;
            set
            {
                if (_riesgoTexto != value)
                {
                    _riesgoTexto = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RiesgoTexto)));
                }
            }
        }

        private int _nivelRiesgo;
        /// <summary>0 = sin color (sin dato o &lt; 5 %), 1 = 5-15 %, 2 = 15-30 %, 3 = ≥ 30 %.</summary>
        public int NivelRiesgo
        {
            get => _nivelRiesgo;
            set
            {
                if (_nivelRiesgo != value)
                {
                    _nivelRiesgo = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NivelRiesgo)));
                }
            }
        }

        private string _motivosRiesgo;
        /// <summary>Los motivos de la predicción, uno por línea (tooltip); null si no hay.</summary>
        public string MotivosRiesgo
        {
            get => _motivosRiesgo;
            set
            {
                if (_motivosRiesgo != value)
                {
                    _motivosRiesgo = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(MotivosRiesgo)));
                }
            }
        }

        // NestoAPI#896 (Carlos, 01/12/26, «que Administración sepa qué hacer con cada recibo»): lo que
        // la API aconseja hacer antes de girarlo (Llamar / WhatsApp / Correo) y el importe en riesgo.
        // Con una API anterior no viene nada y todo queda a null (las columnas no se enseñan).
        private string _accion;
        /// <summary>«Llamar», «WhatsApp» o «Correo» (Accion de la API); null sin dato.</summary>
        public string Accion
        {
            get => _accion;
            set
            {
                if (_accion != value)
                {
                    _accion = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Accion)));
                }
            }
        }

        private int _ordenAccion;
        /// <summary>Para ordenar la columna «Qué hacer»: 3 llamar, 2 WhatsApp, 1 correo, 0 sin dato.</summary>
        public int OrdenAccion
        {
            get => _ordenAccion;
            set
            {
                if (_ordenAccion != value)
                {
                    _ordenAccion = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(OrdenAccion)));
                }
            }
        }

        private string _textoAccion;
        /// <summary>«Llamar antes de girar», «WhatsApp con confirmación de lectura», «Solo el correo de siempre».</summary>
        public string TextoAccion
        {
            get => _textoAccion;
            set
            {
                if (_textoAccion != value)
                {
                    _textoAccion = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TextoAccion)));
                }
            }
        }

        private string _motivoAccion;
        /// <summary>Por qué esa acción (tooltip y en pequeño debajo); null si no viene.</summary>
        public string MotivoAccion
        {
            get => _motivoAccion;
            set
            {
                if (_motivoAccion != value)
                {
                    _motivoAccion = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(MotivoAccion)));
                }
            }
        }

        private decimal? _importeEnRiesgo;
        /// <summary>Importe del recibo por su probabilidad de devolución (ImporteEnRiesgo de la API); null sin dato.</summary>
        public decimal? ImporteEnRiesgo
        {
            get => _importeEnRiesgo;
            set
            {
                if (_importeEnRiesgo != value)
                {
                    _importeEnRiesgo = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ImporteEnRiesgo)));
                }
            }
        }

        // NestoAPI#896 (Carlos, 02/12/26): la gestión hecha con el recibo (para que el modelo no aprenda mal cuando una
        // llamada evita la devolución) y el grupo de control. Con una API anterior no viene nada y todo queda vacío.
        private bool _grupoControl;
        /// <summary>True = recibo del grupo de control (solo el correo, para medir si las llamadas sirven).</summary>
        public bool GrupoControl
        {
            get => _grupoControl;
            set
            {
                if (_grupoControl != value)
                {
                    _grupoControl = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GrupoControl)));
                }
            }
        }

        private string _nombreCliente;
        /// <summary>El nombre del cliente que manda la API del riesgo (Nombre); null sin dato.</summary>
        public string NombreCliente
        {
            get => _nombreCliente;
            set
            {
                if (_nombreCliente != value)
                {
                    _nombreCliente = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NombreCliente)));
                }
            }
        }

        private GestionImpagoModel _gestion;
        /// <summary>La última gestión apuntada con el recibo; null si no hay.</summary>
        public GestionImpagoModel Gestion
        {
            get => _gestion;
            set
            {
                if (_gestion != value)
                {
                    _gestion = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Gestion)));
                }
            }
        }

        private int _numeroGestiones;
        /// <summary>Cuántas gestiones hay apuntadas con el recibo.</summary>
        public int NumeroGestiones
        {
            get => _numeroGestiones;
            set
            {
                if (_numeroGestiones != value)
                {
                    _numeroGestiones = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NumeroGestiones)));
                }
            }
        }

        private string _textoGestion;
        /// <summary>La columna «Gestión»: «Llamada · No contesta · 02/12 10:15 · Ana»; null si no hay.</summary>
        public string TextoGestion
        {
            get => _textoGestion;
            set
            {
                if (_textoGestion != value)
                {
                    _textoGestion = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TextoGestion)));
                }
            }
        }

        private string _ayudaGestion;
        /// <summary>Tooltip de la columna «Gestión»: la nota y, si hay más de una, «N gestiones»; null si no hay nada.</summary>
        public string AyudaGestion
        {
            get => _ayudaGestion;
            set
            {
                if (_ayudaGestion != value)
                {
                    _ayudaGestion = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AyudaGestion)));
                }
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }

    /// <summary>
    /// NestoAPI#896 (27/11/26): respuesta de GET api/Remesas/ModeloImpagados/Candidatos
    /// (CandidatosRiesgoImpagosDTO del API). Solo llega con 200 a Dirección e Informática.
    /// </summary>
    public class CandidatosRiesgoImpagosModel
    {
        public DateTime Fecha { get; set; }
        public string VersionModelo { get; set; }
        public bool ConModelo { get; set; }
        public string Mensaje { get; set; }
        public TotalRiesgoImpagosModel Total { get; set; }
        public List<TramoRiesgoImpagosModel> Tramos { get; set; } = new List<TramoRiesgoImpagosModel>();
        public List<EfectoRiesgoImpagoModel> Efectos { get; set; } = new List<EfectoRiesgoImpagoModel>();
        /// <summary>01/12/26: los límites de cada acción; null con una API anterior.</summary>
        public UmbralesRiesgoImpagosModel Umbrales { get; set; }
        /// <summary>02/12/26: los canales y resultados con los que se apunta una gestión; null con una API anterior (no se ofrece apuntar).</summary>
        public OpcionesGestionImpagoModel OpcionesGestion { get; set; }
    }

    public class TotalRiesgoImpagosModel
    {
        public int Recibos { get; set; }
        public decimal Importe { get; set; }
        public double? DevolucionesEsperadas { get; set; }
        public decimal? ImporteEnRiesgo { get; set; }
        // 01/12/26: null con una API anterior.
        public int? Llamadas { get; set; }
        public int? WhatsApps { get; set; }
        public decimal? ImporteEnRiesgoLlamadas { get; set; }
        // 02/12/26: recibos del grupo de control; null con una API anterior.
        public int? Control { get; set; }
    }

    /// <summary>NestoAPI#896 (01/12/26): desde qué probabilidad se aconseja llamar o mandar un WhatsApp.</summary>
    public class UmbralesRiesgoImpagosModel
    {
        public double? LlamarDesde { get; set; }
        public double? WhatsAppDesde { get; set; }
        public decimal? ImporteGrande { get; set; }
        public double? LlamarImporteGrandeDesde { get; set; }
        /// <summary>02/12/26: el porcentaje de recibos que van al grupo de control; null con una API anterior.</summary>
        public int? ControlPorcentaje { get; set; }
    }

    public class TramoRiesgoImpagosModel
    {
        public string Tramo { get; set; }
        public int Recibos { get; set; }
        public decimal Importe { get; set; }
        public double DevolucionesEsperadas { get; set; }
    }

    public class EfectoRiesgoImpagoModel
    {
        public string Empresa { get; set; }
        public string Cliente { get; set; }
        public string Contacto { get; set; }
        public string Nombre { get; set; }
        public string Documento { get; set; }
        public string Efecto { get; set; }
        public decimal Importe { get; set; }
        public DateTime? FechaVto { get; set; }
        public int NumOrden { get; set; }
        public bool Preseleccionado { get; set; }
        public string MotivoRetencion { get; set; }
        public double? Probabilidad { get; set; }
        public double? ProbabilidadRegla { get; set; }
        public string Tramo { get; set; }
        public List<string> Motivos { get; set; } = new List<string>();
        // 01/12/26 (aditivos; null con una API anterior)
        public string Accion { get; set; }
        public string TextoAccion { get; set; }
        public string MotivoAccion { get; set; }
        public decimal? ImporteEnRiesgo { get; set; }
        // 02/12/26 (aditivos; false/null con una API anterior)
        public bool GrupoControl { get; set; }
        /// <summary>Lo que se habría aconsejado si no fuera de control («Llamar» o «WhatsApp»); null si no lo es.</summary>
        public string AccionSinControl { get; set; }
        /// <summary>La última gestión apuntada; null si no hay.</summary>
        public GestionImpagoModel Gestion { get; set; }
        /// <summary>Cuántas gestiones hay apuntadas; null con una API anterior.</summary>
        public int? Gestiones { get; set; }
    }

    /// <summary>
    /// NestoAPI#896 (02/12/26): una gestión apuntada con un recibo (la última, en Candidatos; las creadas, en la
    /// respuesta del POST api/Remesas/ModeloImpagados/Gestiones, que además trae su NumOrden).
    /// </summary>
    public class GestionImpagoModel
    {
        public int Id { get; set; }
        public int NumOrden { get; set; }
        public DateTime Fecha { get; set; }
        public string Usuario { get; set; }
        public string Canal { get; set; }
        public string Resultado { get; set; }
        public string TextoResultado { get; set; }
        public string Nota { get; set; }
    }

    /// <summary>NestoAPI#896 (02/12/26): lo que se puede apuntar. La pantalla pinta lo que venga, sin copiar textos ni códigos.</summary>
    public class OpcionesGestionImpagoModel
    {
        public List<OpcionCanalGestionImpagoModel> Canales { get; set; } = new List<OpcionCanalGestionImpagoModel>();
        public List<OpcionResultadoGestionImpagoModel> Resultados { get; set; } = new List<OpcionResultadoGestionImpagoModel>();
    }

    public class OpcionCanalGestionImpagoModel
    {
        public string Codigo { get; set; }
        public string Texto { get; set; }
    }

    public class OpcionResultadoGestionImpagoModel
    {
        public string Codigo { get; set; }
        public string Texto { get; set; }
        /// <summary>Los códigos de canal con los que se puede elegir este resultado.</summary>
        public List<string> Canales { get; set; } = new List<string>();
        public bool NotaObligatoria { get; set; }
    }

    /// <summary>NestoAPI#896 (02/12/26): cuerpo del POST api/Remesas/ModeloImpagados/Gestiones.</summary>
    public class ApuntarGestionImpagoModel
    {
        public string Empresa { get; set; }
        public string Canal { get; set; }
        public string Resultado { get; set; }
        public string Nota { get; set; }
        public string VersionModelo { get; set; }
        public List<EfectoGestionImpagoModel> Efectos { get; set; } = new List<EfectoGestionImpagoModel>();
    }

    public class EfectoGestionImpagoModel
    {
        public int NumOrden { get; set; }
        public string Cliente { get; set; }
        public string Contacto { get; set; }
        public string Documento { get; set; }
        public string Efecto { get; set; }
        public decimal Importe { get; set; }
        public double? Probabilidad { get; set; }
        /// <summary>La acción que se enseñaba (Accion de Candidatos).</summary>
        public string AccionRecomendada { get; set; }
        public bool GrupoControl { get; set; }
    }

    /// <summary>Respuesta del POST api/Remesas (NestoAPI#332).</summary>
    public class CrearRemesaResponseModel
    {
        public int NumeroRemesa { get; set; }
        public decimal Importe { get; set; }
        public int NumeroEfectos { get; set; }
    }

    /// <summary>
    /// NestoAPI#380 (ajuste 17/08/26, caso real 38429): movimiento negativo pendiente de un
    /// cliente, para que el aviso previo a crear la remesa muestre QUÉ es cada negativo (una
    /// señal de un curso que se facturará en septiembre no se liquida contra estos recibos;
    /// un abono de mercancía devuelta sí puede interesar) y el usuario decida con criterio.
    /// Se deserializa del ExtractoClienteDTO del API (GET ExtractosCliente?cliente=...).
    /// </summary>
    public class NegativoPendienteModel
    {
        public string Cliente { get; set; }
        public DateTime Fecha { get; set; }
        public string Concepto { get; set; }
        public decimal ImportePendiente { get; set; }
    }
}
