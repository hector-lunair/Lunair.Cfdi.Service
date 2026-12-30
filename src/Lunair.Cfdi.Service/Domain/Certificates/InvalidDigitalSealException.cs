namespace Lunair.Cfdi.Service.Domain.Certificates;

public class InvalidDigitalSealException(string message, Exception? innerException = null)
    : Exception(message, innerException);
