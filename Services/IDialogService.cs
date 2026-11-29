using System.Collections.Generic;
using System.Threading.Tasks;
using NodePulse.Models;

namespace NodePulse.Services
{
    public interface IDialogService
    {
        Task ShowMessageAsync(string title, string message);
        Task<bool> ShowConfirmAsync(string title, string message);
        Task<string?> PickFolderAsync(string title);
        Task<string?> PickFileAsync(string title, string[] patterns);
        Task<string?> ShowTextInputAsync(string title, string label, string defaultValue = "");
        Task<YggdrasilLoginResult?> ShowYggdrasilLoginAsync();

        Task<MicrosoftLoginResult?> ShowMicrosoftLoginAsync();

        Task<ProfileInfo?> ShowProfileSelectAsync(string title, List<ProfileInfo> profiles);

        Task<string?> ShowSaveFileAsync(
            string title,
            string suggestedFileName,
            string defaultExtension = "jar",
            string? startDirectory = null);

        Task<string?> ShowSkinManagerAsync(Account account);
    }
}