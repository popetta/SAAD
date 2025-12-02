using Android.Util;
using Firebase.Database;
using Firebase.Database.Query;
using Microsoft.Maui.Graphics.Platform;
using Microsoft.Maui.Media;
using SAAD.Helpers;
using SAAD.Models;
using SAAD.Services;
using System.Diagnostics;
using System.Text;

namespace SAAD.Views
{
    public partial class CadastroAlunoPage : ContentPage
    {
        private readonly FirebaseClient firebaseClient;
        private readonly FaceRecognitionService _faceService; // Serviço do Face++
        private string fotoBase64;
        private byte[] fotoBytes; // Guardamos os bytes para enviar ao serviço

        public CadastroAlunoPage()
        {
            InitializeComponent();

            firebaseClient = new FirebaseClient(
                SecretsManager.FirebaseUrl,
                new FirebaseOptions
                {
                    AuthTokenAsyncFactory = () => Task.FromResult(SecretsManager.FirebaseSecret)
                });

            _faceService = new FaceRecognitionService();
        }

        private async void OnCapturarFotoClicked(object sender, EventArgs e)
        {
            try
            {
                if (MediaPicker.Default.IsCaptureSupported)
                {
                    var photo = await MediaPicker.CapturePhotoAsync();
                    if (photo == null) return;

                    using var stream = await photo.OpenReadAsync();
                    using var memoryStream = new MemoryStream();
                    await stream.CopyToAsync(memoryStream);

                    fotoBytes = memoryStream.ToArray();
                    fotoBase64 = Convert.ToBase64String(fotoBytes);

                    FotoPreview.Source = ImageSource.FromStream(() => new MemoryStream(fotoBytes));
                    FotoPreview.IsVisible = true;
                }
                else
                {
                    await DisplayAlert("Erro", "Câmera não suportada.", "OK");
                }
            }
            catch (Exception ex)
            {
                await DisplayAlert("Erro", $"Falha na câmera: {ex.Message}", "OK");
            }
        }

        private async void OnSalvarAlunoClicked(object sender, EventArgs e)
        {
            if (IsBusy) return;

            var nome = NomeEntry.Text?.Trim();
            var email = EmailEntry.Text?.Trim();
            var ra = RaEntry.Text?.Trim();

            if (string.IsNullOrEmpty(nome) || string.IsNullOrEmpty(email) || fotoBytes == null)
            {
                await DisplayAlert("Aviso", "Preencha todos os campos e tire a foto.", "OK");
                return;
            }

            try
            {
                IsBusy = true;
                LoadingIndicator.IsRunning = true;
                LoadingIndicator.IsVisible = true;
                BtnSalvar.IsEnabled = false;

                // 🔥 Compressão (reduz 90% do tamanho)
                var fotoReduzida = await ReduzirImagemAsync(fotoBytes, 600);

                var novoAluno = new User
                {
                    Nome = nome,
                    Email = email,
                    RegistroAcademico = ra ?? "",
                    UserType = "Aluno",
                    FaceImageBase64 = Convert.ToBase64String(fotoReduzida)
                };

                // 🔥 FAZ TUDO FORA DA UI THREAD
                var resultadoFirebase = await Task.Run(async () =>
                {
                    return await firebaseClient.Child("users").PostAsync(novoAluno);
                });

                var firebaseId = resultadoFirebase.Key;

                // 🔥 Envia foto reduzida ao Face++
                bool sucessoFace = await Task.Run(async () =>
                {
                    using var ms = new MemoryStream(fotoReduzida);
                    return await _faceService.AdicionarRostoAoFaceSetAsync(ms, firebaseId);
                });

                if (!sucessoFace)
                {
                    await DisplayAlert("Aviso", "Salvo, mas Face++ não detectou o rosto.", "OK");
                }
                else
                {
                    await DisplayAlert("Sucesso", "Aluno cadastrado e rosto treinado!", "OK");
                }

                await Navigation.PopAsync();
            }
            catch (Exception ex)
            {
                //Debug.WriteLine(ex.Message);
                Log.Info("FACE_DEBUG", ex.Message);

                await DisplayAlert("Erro", $"Falha ao salvar: {ex.Message}", "OK");
            }
            finally
            {
                IsBusy = false;
                LoadingIndicator.IsRunning = false;
                LoadingIndicator.IsVisible = false;
                BtnSalvar.IsEnabled = true;
            }
        }
        private async Task<byte[]> ReduzirImagemAsync(byte[] imagemOriginal, int larguraMax)
        {
            // Carrega a imagem usando MAUI Graphics
            Microsoft.Maui.Graphics.IImage? image;

            using (var ms = new MemoryStream(imagemOriginal))
            {
                image = PlatformImage.FromStream(ms);
            }

            if (image == null)
                return imagemOriginal;

            double scale = (double)larguraMax / image.Width;
            int newWidth = larguraMax;
            int newHeight = (int)(image.Height * scale);

            // Redimensiona
            var resized = image.Resize(newWidth, newHeight);

            using var output = new MemoryStream();

            // Aqui a qualidade vai de 0 a 1
            resized.Save(output, ImageFormat.Jpeg, 0.6f);

            return output.ToArray();
        }



    }
}

