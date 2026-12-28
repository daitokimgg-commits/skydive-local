namespace Skydive;

internal static class Checkout
{
    internal static bool MayCharge(Hit hit,string request)
    {
        if(hit.Type==System.Windows.Automation.ControlType.TabItem)return false;
        string text=string.Join(' ',hit.Label,hit.Id,request);
        if(Regex.IsMatch(text,@"(?i)оплат(?:ить|и|а|у|е|ой)|списать|заплатить|плат[её]ж|перевести деньги|подтвердить (?:заказ|покупку|перевод|подписку)|купить|оформить (?:заказ|подписку)|заказать|finish purchase|place.?order|buy.?now|confirm.?(?:purchase|order|payment)|\bpay\b|pay.?now|checkout.?submit|subscribe.?now"))return true;
        return Regex.IsMatch(hit.Window.Title,@"(?i)оплат|банк|checkout|оформлени[ея] заказа|payment|перевод средств")&&
            (hit.Custom||Regex.IsMatch(text,@"(?i)подтверд|продолж|готово|\bок\b|отправ|заверш|соглас|proceed|confirm|continue|submit|finish|accept"));
    }
}
