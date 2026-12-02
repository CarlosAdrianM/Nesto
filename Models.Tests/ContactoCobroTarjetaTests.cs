using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Models;
using System.Collections.Generic;

namespace Models.Tests
{
    /// <summary>
    /// Sugerencia 1554 (María José, aprobada por Carlos 02/12/26): el móvil y el correo de la ficha que se proponen para el
    /// enlace de cobro con tarjeta, y la regla de no pisar lo que ha escrito el usuario.
    /// </summary>
    [TestClass]
    public class ContactoCobroTarjetaTests
    {
        [DataTestMethod]
        [DataRow("612345678", "612345678")]
        [DataRow("712 34 56 78", "712345678")]
        [DataRow("612.34.56.78", "612345678")]
        [DataRow("+34 612 345 678", "612345678")]
        [DataRow("0034612345678", "612345678")]
        [DataRow("(612)-345-678", "612345678")]
        public void Movil_LimpiaSeparadoresYPrefijo(string telefono, string esperado)
        {
            Assert.AreEqual(esperado, ContactoCobroTarjeta.Movil(telefono));
        }

        [TestMethod]
        public void Movil_VariosTelefonos_ElPrimeroQueSeaMovil()
        {
            Assert.AreEqual("654321987", ContactoCobroTarjeta.Movil("916281914/654321987/612345678"));
        }

        [DataTestMethod]
        [DataRow(null)]
        [DataRow("")]
        [DataRow("916281914")]
        [DataRow("812345678")]
        [DataRow("61234567")]
        [DataRow("6123456789")]
        [DataRow("+44 7123 456789")]
        public void Movil_SinMovilEspanolValido_Vacio(string telefono)
        {
            Assert.AreEqual(string.Empty, ContactoCobroTarjeta.Movil(telefono));
        }

        [TestMethod]
        public void Correo_PrefiereElDeFacturaElectronica()
        {
            var personas = new List<PersonaContactoCorreo>
            {
                new PersonaContactoCorreo(14, "tienda@cliente.es"),
                new PersonaContactoCorreo(22, " facturas@cliente.es ")
            };
            Assert.AreEqual("facturas@cliente.es", ContactoCobroTarjeta.Correo(personas));
        }

        [TestMethod]
        public void Correo_SinFacturaElectronica_ElPrimeroConCorreo()
        {
            var personas = new List<PersonaContactoCorreo>
            {
                new PersonaContactoCorreo(14, null),
                new PersonaContactoCorreo(14, "tienda@cliente.es")
            };
            Assert.AreEqual("tienda@cliente.es", ContactoCobroTarjeta.Correo(personas));
        }

        [TestMethod]
        public void Correo_SinPersonasOSinCorreos_Vacio()
        {
            Assert.AreEqual(string.Empty, ContactoCobroTarjeta.Correo(null));
            Assert.AreEqual(string.Empty, ContactoCobroTarjeta.Correo(new List<PersonaContactoCorreo>()));
            Assert.AreEqual(string.Empty, ContactoCobroTarjeta.Correo(new List<PersonaContactoCorreo> { new PersonaContactoCorreo(14, " ") }));
        }

        [TestMethod]
        public void Rellenar_CampoVacio_PoneLoPropuesto()
        {
            Assert.AreEqual("612345678", ContactoCobroTarjeta.Rellenar(null, null, "612345678"));
            Assert.AreEqual("612345678", ContactoCobroTarjeta.Rellenar("  ", null, "612345678"));
        }

        [TestMethod]
        public void Rellenar_LoEscritoPorElUsuario_NoSePisa()
        {
            Assert.AreEqual("699999999", ContactoCobroTarjeta.Rellenar("699999999", null, "612345678"));
            Assert.AreEqual("699999999", ContactoCobroTarjeta.Rellenar("699999999", "611111111", "612345678"));
        }

        [TestMethod]
        public void Rellenar_LoRellenadoAntesDeOtraFicha_SeCambia()
        {
            Assert.AreEqual("612345678", ContactoCobroTarjeta.Rellenar("611111111", "611111111", "612345678"));
            Assert.AreEqual(string.Empty, ContactoCobroTarjeta.Rellenar("611111111", "611111111", string.Empty));
        }

        [TestMethod]
        public void Rellenar_VacioYSinPropuesta_LoDejaComoEstaba()
        {
            Assert.IsNull(ContactoCobroTarjeta.Rellenar(null, null, string.Empty));
        }

        [TestMethod]
        public void Aplicar_ApuntaLoRellenadoYNoLoTecleado()
        {
            string rellenado = null;
            string valor = ContactoCobroTarjeta.Aplicar(null, ref rellenado, "a@b.es");
            Assert.AreEqual("a@b.es", valor);
            Assert.AreEqual("a@b.es", rellenado);

            valor = ContactoCobroTarjeta.Aplicar("otro@b.es", ref rellenado, "c@d.es");
            Assert.AreEqual("otro@b.es", valor);
        }

        [TestMethod]
        public void HayQueRellenar_SoloSiAlgunoEstaVacioOEsDeAntes()
        {
            Assert.IsTrue(ContactoCobroTarjeta.HayQueRellenar(null, null, "699999999", null));
            Assert.IsTrue(ContactoCobroTarjeta.HayQueRellenar("a@b.es", "a@b.es", "699999999", null));
            Assert.IsFalse(ContactoCobroTarjeta.HayQueRellenar("x@b.es", "a@b.es", "699999999", null));
        }
    }
}
