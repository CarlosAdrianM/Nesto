using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace ControlesUsuario.Models
{
    public class ClienteDTO : INotifyPropertyChanged, IFiltrableItem
    {
        public event PropertyChangedEventHandler PropertyChanged;

        public string empresa { get; set; }
        private string _cliente;
        public string cliente {
            get 
            {
                return _cliente;
            }
            set {
                _cliente = value;
                OnPropertyChanged(nameof(cliente));
            }
        }
        private string _contacto;
        public string contacto {
            get {
                return _contacto;
            }
            set {
                _contacto = value;
                OnPropertyChanged(nameof(contacto));
            }
        }
        public string nombre { get; set; }
        public string direccion { get; set; }
        /// <summary>NestoAPI#879: Dirección + Dirección 2, para pantalla (la API la compone; con la API vieja no llega).</summary>
        public string direccionCompleta { get; set; }
        /// <summary>NestoAPI#879: lo que pinta el selector (y la cabecera del pedido): la completa o, si no llega, la de siempre.</summary>
        [Newtonsoft.Json.JsonIgnore]
        public string DireccionMostrar => DireccionParaMostrar.Elegir(direccion, direccionCompleta);
        public string poblacion { get; set; }
        public string telefono { get; set; }
        public string codigoPostal { get; set; }
        public string provincia { get; set; }
        public string comentarios { get; set; }
        public int estado { get; set; }
        /// <summary>
        /// Nesto#656 (sugerencia 1516 de Paloma, Carlos 30/11/26): el nombre del estado («Visita de comercial», «Escuela»…) que manda la
        /// API (NestoAPI, tabla EstadosCliente). Se pinta en pequeño junto al número de cliente; con la API antigua no llega (null).
        /// </summary>
        public string nombreEstado { get; set; }
        /// <summary>Nesto#656: el texto que se pinta (recortado) o null si no hay nombre.</summary>
        [Newtonsoft.Json.JsonIgnore]
        public string NombreEstadoMostrar => string.IsNullOrWhiteSpace(nombreEstado) ? null : nombreEstado.Trim();
        /// <summary>Nesto#656: si no llega el nombre (API antigua o estado sin nombre), el texto va colapsado.</summary>
        [Newtonsoft.Json.JsonIgnore]
        public bool TieneNombreEstado => NombreEstadoMostrar != null;
        public string vendedor { get; set; }
        public string cifNif { get; set; }
        // NestoAPI#464: lo que sabe la ficha y si la pantalla de rapport tiene que preguntarlo. La
        // regla (hoy, código postal de Madrid) la calcula la API; aquí solo se lee el resultado.
        public byte? empleados { get; set; }
        public DateTime? empleadosFecha { get; set; }
        public bool preguntarEmpleados { get; set; }
        public string poblacionConCodigoPostal {
            get
            {
                return string.Format("{0} {1} ({2})", codigoPostal?.Trim(), poblacion?.Trim(), provincia?.Trim());
            } 
        }
        public List<VendedorGrupoProductoDTO> VendedoresGrupoProducto { get; set; }

        private void OnPropertyChanged([CallerMemberName] String propertyName = "")
        {
            if (PropertyChanged != null)
            {
                PropertyChanged(this, new PropertyChangedEventArgs(propertyName));
            }
        }

        public bool Contains(string filtro)
        {
            return (nombre != null && nombre.ToLower().Contains(filtro)) ||
                   (direccion != null && direccion.ToLower().Contains(filtro)) ||
                   (direccionCompleta != null && direccionCompleta.ToLower().Contains(filtro)) ||
                   (telefono != null && telefono.ToLower().Contains(filtro)) ||
                   (poblacion != null && poblacion.ToLower().Contains(filtro));
        }
    }

    public class VendedorGrupoProductoDTO
    {
        public string GrupoProducto { get; set; }
        public string Vendedor { get; set; }
    }
}
