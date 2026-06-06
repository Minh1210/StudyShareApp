using StudyShare.Desktop.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace StudyShare.Desktop;

public partial class MainWindow : Window
{
    private readonly DesktopBackend _backend;

    public MainWindow(DesktopBackend backend)
    {
        InitializeComponent();
        _backend = backend;
        Loaded += MainWindow_Loaded;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await _backend.InitializeAsync();
            LoadingOverlay.Visibility = Visibility.Collapsed;
            ShowLogin();
        }
        catch (Exception ex)
        {
            LoadingText.Text = $"Không thể khởi động dữ liệu: {ex.Message}";
        }
    }

    private async void Login_Click(object sender, RoutedEventArgs e)
    {
        SetLoginError("");

        var result = await _backend.LoginAsync(LoginEmailBox.Text, LoginPasswordBox.Password);
        if (!result.Succeeded || result.User == null)
        {
            SetLoginError(result.Message);
            return;
        }

        await ShowApplicationAsync();
    }

    private async void Register_Click(object sender, RoutedEventArgs e)
    {
        SetRegisterError("");

        if (string.IsNullOrWhiteSpace(RegisterNameBox.Text) ||
            string.IsNullOrWhiteSpace(RegisterEmailBox.Text) ||
            string.IsNullOrWhiteSpace(RegisterPasswordBox.Password))
        {
            SetRegisterError("Vui lòng nhập đầy đủ thông tin đăng ký.");
            return;
        }

        if (RegisterPasswordBox.Password != RegisterConfirmPasswordBox.Password)
        {
            SetRegisterError("Mật khẩu xác nhận không khớp.");
            return;
        }

        var result = await _backend.RegisterAsync(
            RegisterNameBox.Text,
            RegisterEmailBox.Text,
            RegisterPasswordBox.Password);

        if (!result.Succeeded)
        {
            SetRegisterError(string.Join(Environment.NewLine, result.Errors.Select(e => e.Description)));
            return;
        }

        RegisterNameBox.Clear();
        RegisterEmailBox.Clear();
        RegisterPasswordBox.Clear();
        RegisterConfirmPasswordBox.Clear();
        ShowLogin();
        SetLoginError("Đăng ký thành công. Bạn có thể đăng nhập ngay.");
    }

    private async Task ShowApplicationAsync()
    {
        var currentUser = _backend.CurrentUser;
        if (currentUser == null)
        {
            return;
        }

        AuthRoot.Visibility = Visibility.Collapsed;
        AppRoot.Visibility = Visibility.Visible;
        WindowTitleText.Text = "StudyShare - Hệ thống";
        CurrentUserNameText.Text = currentUser.FullName;
        CurrentUserRoleText.Text = currentUser.IsAdmin ? "QUẢN TRỊ VIÊN" : "HỌC VIÊN";
        DashboardSubtitleText.Text = $"Xin chào {currentUser.FullName}! Đây là tình trạng StudyShare hôm nay.";

        await ShowDashboardAsync();
    }

    private async Task ShowDashboardAsync()
    {
        ShowPanel(DashboardPanel);

        var snapshot = await _backend.GetDashboardAsync();
        TotalUsersText.Text = snapshot.TotalUsers.ToString();
        TotalDocsText.Text = snapshot.TotalDocuments.ToString();
        PendingDocsText.Text = snapshot.PendingDocuments.ToString();
        QuestionsText.Text = snapshot.TotalQuestions.ToString();
        PendingDocsGrid.ItemsSource = snapshot.PendingDocumentRows;
        TopUsersGrid.ItemsSource = snapshot.TopUsers;
    }

    private async Task ShowDocumentsAsync()
    {
        ShowPanel(DocumentsPanel);
        ApprovedDocsGrid.ItemsSource = await _backend.GetApprovedDocumentsAsync(DocSearchBox.Text);
    }

    private async Task ShowUsersAsync()
    {
        if (_backend.CurrentUser?.IsAdmin != true)
        {
            MessageBox.Show("Chỉ quản trị viên mới được mở màn hình người dùng.", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        ShowPanel(UsersPanel);
        UsersGrid.ItemsSource = await _backend.GetUsersAsync();
    }

    private async void DashboardNav_Click(object sender, RoutedEventArgs e) => await ShowDashboardAsync();

    private async void DocumentsNav_Click(object sender, RoutedEventArgs e) => await ShowDocumentsAsync();

    private async void UsersNav_Click(object sender, RoutedEventArgs e) => await ShowUsersAsync();

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (DashboardPanel.Visibility == Visibility.Visible)
        {
            await ShowDashboardAsync();
        }
        else if (DocumentsPanel.Visibility == Visibility.Visible)
        {
            await ShowDocumentsAsync();
        }
        else if (CategoriesPanel.Visibility == Visibility.Visible)
        {
            await ShowCategoriesAsync();
        }
        else if (QuestionsPanel.Visibility == Visibility.Visible)
        {
            await ShowQuestionsAsync();
        }
        else if (RankingPanel.Visibility == Visibility.Visible)
        {
            await ShowRankingAsync();
        }
        else if (UsersPanel.Visibility == Visibility.Visible)
        {
            await ShowUsersAsync();
        }
    }

    private async void ApproveSelectedDocument_Click(object sender, RoutedEventArgs e)
    {
        if (_backend.CurrentUser?.IsAdmin != true)
        {
            MessageBox.Show("Chỉ quản trị viên mới được duyệt tài liệu.", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (PendingDocsGrid.SelectedItem is not DesktopDocumentRow document)
        {
            MessageBox.Show("Chọn một tài liệu cần duyệt.", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        await _backend.ApproveDocumentAsync(document.Id);
        await ShowDashboardAsync();
    }

    private async void ToggleSelectedUserBan_Click(object sender, RoutedEventArgs e)
    {
        if (UsersGrid.SelectedItem is not DesktopUserRow user)
        {
            MessageBox.Show("Chọn một người dùng cần xử lý.", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (_backend.CurrentUser?.Id == user.Id)
        {
            MessageBox.Show("Không thể khóa chính tài khoản đang đăng nhập.", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        await _backend.ToggleBanAsync(user.Id);
        await ShowUsersAsync();
        await ShowDashboardAsync();
        await ShowUsersAsync();
    }

    private void Logout_Click(object sender, RoutedEventArgs e)
    {
        _backend.Logout();
        LoginPasswordBox.Clear();
        AppRoot.Visibility = Visibility.Collapsed;
        AuthRoot.Visibility = Visibility.Visible;
        ShowLogin();
    }

    private void ShowRegister_Click(object sender, RoutedEventArgs e)
    {
        RegisterPanel.Visibility = Visibility.Visible;
        LoginPanel.Visibility = Visibility.Collapsed;
        WindowTitleText.Text = "StudyShare - Đăng ký tài khoản";
    }

    private void ShowLogin_Click(object sender, RoutedEventArgs e)
    {
        ShowLogin();
    }

    private void ShowLogin()
    {
        LoginPanel.Visibility = Visibility.Visible;
        RegisterPanel.Visibility = Visibility.Collapsed;
        WindowTitleText.Text = "StudyShare - Đăng nhập";
    }

    private void SetLoginError(string message)
    {
        LoginErrorText.Text = message;
        LoginErrorText.Visibility = string.IsNullOrWhiteSpace(message) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SetRegisterError(string message)
    {
        RegisterErrorText.Text = message;
        RegisterErrorText.Visibility = string.IsNullOrWhiteSpace(message) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ShowPanel(UIElement panel)
    {
        DashboardPanel.Visibility = panel == DashboardPanel ? Visibility.Visible : Visibility.Collapsed;
        DocumentsPanel.Visibility = panel == DocumentsPanel ? Visibility.Visible : Visibility.Collapsed;
        CategoriesPanel.Visibility = panel == CategoriesPanel ? Visibility.Visible : Visibility.Collapsed;
        QuestionsPanel.Visibility = panel == QuestionsPanel ? Visibility.Visible : Visibility.Collapsed;
        RankingPanel.Visibility = panel == RankingPanel ? Visibility.Visible : Visibility.Collapsed;
        UsersPanel.Visibility = panel == UsersPanel ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task ShowCategoriesAsync()
    {
        ShowPanel(CategoriesPanel);
        CategoriesGrid.ItemsSource = await _backend.GetCategoriesAsync();
    }

    private async void CategoriesNav_Click(object sender, RoutedEventArgs e) => await ShowCategoriesAsync();

    private int? _editingCategoryId;

    private void AddCategory_Click(object sender, RoutedEventArgs e)
    {
        if (_backend.CurrentUser?.IsAdmin != true)
        {
            MessageBox.Show("Chỉ quản trị viên mới được thao tác danh mục.", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        _editingCategoryId = null;
        CategoryTitleText.Text = "Thêm danh mục mới";
        CategoryNameBox.Clear();
        CategoryDescBox.Clear();
        CategoryOverlay.Visibility = Visibility.Visible;
    }

    private void EditCategory_Click(object sender, RoutedEventArgs e)
    {
        if (_backend.CurrentUser?.IsAdmin != true)
        {
            MessageBox.Show("Chỉ quản trị viên mới được thao tác danh mục.", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (CategoriesGrid.SelectedItem is not DesktopCategoryRow category)
        {
            MessageBox.Show("Chọn một danh mục cần sửa.", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _editingCategoryId = category.Id;
        CategoryTitleText.Text = "Chỉnh sửa danh mục";
        CategoryNameBox.Text = category.Name;
        CategoryDescBox.Text = category.Description;
        CategoryOverlay.Visibility = Visibility.Visible;
    }

    private async void DeleteCategory_Click(object sender, RoutedEventArgs e)
    {
        if (_backend.CurrentUser?.IsAdmin != true)
        {
            MessageBox.Show("Chỉ quản trị viên mới được thao tác danh mục.", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (CategoriesGrid.SelectedItem is not DesktopCategoryRow category)
        {
            MessageBox.Show("Chọn một danh mục cần xóa.", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var result = MessageBox.Show($"Bạn có chắc chắn muốn xóa danh mục '{category.Name}'? Tất cả tài liệu thuộc danh mục này sẽ mất phân loại.", "StudyShare", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (result == MessageBoxResult.Yes)
        {
            await _backend.DeleteCategoryAsync(category.Id);
            await ShowCategoriesAsync();
        }
    }

    private void CloseCategoryOverlay_Click(object sender, RoutedEventArgs e)
    {
        CategoryOverlay.Visibility = Visibility.Collapsed;
    }

    private async void SubmitCategory_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(CategoryNameBox.Text))
        {
            MessageBox.Show("Tên danh mục không được để trống.", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        bool success;
        if (_editingCategoryId == null)
        {
            success = await _backend.CreateCategoryAsync(CategoryNameBox.Text, CategoryDescBox.Text);
        }
        else
        {
            success = await _backend.UpdateCategoryAsync(_editingCategoryId.Value, CategoryNameBox.Text, CategoryDescBox.Text);
        }

        if (success)
        {
            CategoryOverlay.Visibility = Visibility.Collapsed;
            await ShowCategoriesAsync();
        }
        else
        {
            MessageBox.Show("Không thể lưu danh mục. Vui lòng thử lại.", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task ShowQuestionsAsync()
    {
        ShowPanel(QuestionsPanel);
        QuestionsListBox.ItemsSource = await _backend.GetQuestionsAsync(QuestionSearchBox.Text);
        QuestionsListBox.SelectedItem = null;
        QuestionDetailsContainer.Visibility = Visibility.Collapsed;
        NoQuestionSelectedContainer.Visibility = Visibility.Visible;
    }

    private async void QuestionsNav_Click(object sender, RoutedEventArgs e) => await ShowQuestionsAsync();

    private async void QuestionSearch_Click(object sender, RoutedEventArgs e) => await ShowQuestionsAsync();

    private async void QuestionSearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            await ShowQuestionsAsync();
        }
    }

    private async void QuestionsListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (QuestionsListBox.SelectedItem is not DesktopQuestionRow question)
        {
            QuestionDetailsContainer.Visibility = Visibility.Collapsed;
            NoQuestionSelectedContainer.Visibility = Visibility.Visible;
            return;
        }

        NoQuestionSelectedContainer.Visibility = Visibility.Collapsed;
        QuestionDetailsContainer.Visibility = Visibility.Visible;

        SelectedQuestionAuthorText.Text = $"Người đăng: {question.AuthorName}";
        SelectedQuestionDateText.Text = $"Đăng lúc: {question.CreatedAt:dd/MM/yyyy HH:mm}";
        SelectedQuestionContentText.Text = question.Content;
        AnswerInputBox.Clear();

        bool canDelete = _backend.CurrentUser?.IsAdmin == true || _backend.CurrentUser?.Id == question.UserId;
        DeleteQuestionBtn.Visibility = canDelete ? Visibility.Visible : Visibility.Collapsed;

        await RefreshAnswersAsync(question.Id);
    }

    private async Task RefreshAnswersAsync(int questionId)
    {
        AnswersListBox.ItemsSource = await _backend.GetAnswersForQuestionAsync(questionId);
    }

    private void AskQuestion_Click(object sender, RoutedEventArgs e)
    {
        NewQuestionBox.Clear();
        AskQuestionOverlay.Visibility = Visibility.Visible;
    }

    private void CloseAskQuestionOverlay_Click(object sender, RoutedEventArgs e)
    {
        AskQuestionOverlay.Visibility = Visibility.Collapsed;
    }

    private async void SubmitQuestion_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NewQuestionBox.Text))
        {
            MessageBox.Show("Nội dung câu hỏi không được để trống.", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var success = await _backend.CreateQuestionAsync(NewQuestionBox.Text);
        if (success)
        {
            AskQuestionOverlay.Visibility = Visibility.Collapsed;
            await ShowQuestionsAsync();
        }
    }

    private async void SubmitAnswer_Click(object sender, RoutedEventArgs e)
    {
        if (QuestionsListBox.SelectedItem is not DesktopQuestionRow question) return;

        if (string.IsNullOrWhiteSpace(AnswerInputBox.Text))
        {
            MessageBox.Show("Vui lòng nhập nội dung câu trả lời.", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var success = await _backend.CreateAnswerAsync(question.Id, AnswerInputBox.Text);
        if (success)
        {
            AnswerInputBox.Clear();
            await RefreshAnswersAsync(question.Id);
            var selectedId = question.Id;
            QuestionsListBox.ItemsSource = await _backend.GetQuestionsAsync(QuestionSearchBox.Text);
            var list = QuestionsListBox.ItemsSource as IReadOnlyList<DesktopQuestionRow>;
            QuestionsListBox.SelectedItem = list?.FirstOrDefault(q => q.Id == selectedId);
        }
    }

    private async void DeleteQuestion_Click(object sender, RoutedEventArgs e)
    {
        if (QuestionsListBox.SelectedItem is not DesktopQuestionRow question) return;

        var result = MessageBox.Show("Bạn có chắc chắn muốn xóa câu hỏi này?", "StudyShare", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (result == MessageBoxResult.Yes)
        {
            await _backend.DeleteQuestionAsync(question.Id);
            await ShowQuestionsAsync();
        }
    }

    private async void DeleteAnswer_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int answerId) return;

        if (QuestionsListBox.SelectedItem is not DesktopQuestionRow question) return;

        var answers = AnswersListBox.ItemsSource as IReadOnlyList<DesktopAnswerRow>;
        var answer = answers?.FirstOrDefault(a => a.Id == answerId);
        if (answer == null) return;

        bool canDelete = _backend.CurrentUser?.IsAdmin == true || _backend.CurrentUser?.Id == answer.UserId;
        if (!canDelete)
        {
            MessageBox.Show("Bạn không có quyền xóa câu trả lời này.", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var result = MessageBox.Show("Bạn có chắc chắn muốn xóa câu trả lời này?", "StudyShare", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (result == MessageBoxResult.Yes)
        {
            await _backend.DeleteAnswerAsync(answerId);
            await RefreshAnswersAsync(question.Id);
            var selectedId = question.Id;
            QuestionsListBox.ItemsSource = await _backend.GetQuestionsAsync(QuestionSearchBox.Text);
            var list = QuestionsListBox.ItemsSource as IReadOnlyList<DesktopQuestionRow>;
            QuestionsListBox.SelectedItem = list?.FirstOrDefault(q => q.Id == selectedId);
        }
    }

    private async Task ShowRankingAsync()
    {
        ShowPanel(RankingPanel);
        RankingsGrid.ItemsSource = await _backend.GetRankingsAsync();
    }

    private async void RankingNav_Click(object sender, RoutedEventArgs e) => await ShowRankingAsync();

    private async void DocSearch_Click(object sender, RoutedEventArgs e) => await ShowDocumentsAsync();

    private async void DocSearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            await ShowDocumentsAsync();
        }
    }

    private async void UploadDoc_Click(object sender, RoutedEventArgs e)
    {
        UploadTitleBox.Clear();
        UploadDescBox.Clear();
        UploadFilePathBox.Clear();
        
        var categories = await _backend.GetCategoriesAsync();
        UploadCategoryCombo.ItemsSource = categories;
        if (categories.Count > 0)
        {
            UploadCategoryCombo.SelectedIndex = 0;
        }

        UploadDocOverlay.Visibility = Visibility.Visible;
    }

    private void SelectFile_Click(object sender, RoutedEventArgs e)
    {
        var openFileDialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Tất cả tài liệu|*.pdf;*.docx;*.doc;*.xls;*.xlsx;*.ppt;*.pptx;*.jpg;*.png;*.zip;*.rar"
        };

        if (openFileDialog.ShowDialog() == true)
        {
            UploadFilePathBox.Text = openFileDialog.FileName;
            if (string.IsNullOrWhiteSpace(UploadTitleBox.Text))
            {
                UploadTitleBox.Text = Path.GetFileNameWithoutExtension(openFileDialog.FileName);
            }
        }
    }

    private void CloseUploadOverlay_Click(object sender, RoutedEventArgs e)
    {
        UploadDocOverlay.Visibility = Visibility.Collapsed;
    }

    private async void SubmitUpload_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(UploadTitleBox.Text))
        {
            MessageBox.Show("Vui lòng nhập tiêu đề tài liệu.", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (UploadCategoryCombo.SelectedValue is not int categoryId)
        {
            MessageBox.Show("Vui lòng chọn danh mục tài liệu.", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (string.IsNullOrWhiteSpace(UploadFilePathBox.Text) || !File.Exists(UploadFilePathBox.Text))
        {
            MessageBox.Show("Vui lòng chọn tệp tin hợp lệ.", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var success = await _backend.UploadDocumentAsync(UploadTitleBox.Text, UploadDescBox.Text, categoryId, UploadFilePathBox.Text);
        if (success)
        {
            UploadDocOverlay.Visibility = Visibility.Collapsed;
            MessageBox.Show("Tải lên thành công! Tài liệu đang chờ duyệt.", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Information);
            await ShowDocumentsAsync();
            await ShowDashboardAsync();
        }
        else
        {
            MessageBox.Show("Tải lên thất bại. Vui lòng thử lại.", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void DownloadDoc_Click(object sender, RoutedEventArgs e)
    {
        if (ApprovedDocsGrid.SelectedItem is not DesktopDocumentRow document)
        {
            MessageBox.Show("Vui lòng chọn tài liệu muốn tải xuống.", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = document.FileName,
            Title = "Lưu tài liệu",
            Filter = "Tệp gốc|*" + Path.GetExtension(document.FileName)
        };

        if (dialog.ShowDialog() == true)
        {
            var destinationFolder = Path.GetDirectoryName(dialog.FileName);
            if (destinationFolder == null) return;

            var result = await _backend.DownloadDocumentAsync(document.Id, destinationFolder);
            if (result.Succeeded)
            {
                MessageBox.Show($"Tải xuống thành công!\nTệp đã lưu tại: {result.FilePath}", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Information);
                if (_backend.CurrentUser != null)
                {
                    DashboardSubtitleText.Text = $"Xin chào {_backend.CurrentUser.FullName}! Đây là tình trạng StudyShare hôm nay. (Bạn có: {_backend.CurrentUser.Points} điểm)";
                }
                await ShowDocumentsAsync();
            }
            else
            {
                MessageBox.Show(result.Message, "StudyShare", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    private async void DeleteDoc_Click(object sender, RoutedEventArgs e)
    {
        if (ApprovedDocsGrid.SelectedItem is not DesktopDocumentRow document)
        {
            MessageBox.Show("Vui lòng chọn tài liệu muốn xóa.", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var result = MessageBox.Show($"Bạn có chắc chắn muốn xóa tài liệu '{document.Title}'?", "StudyShare", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (result == MessageBoxResult.Yes)
        {
            var success = await _backend.DeleteDocumentAsync(document.Id);
            if (success)
            {
                MessageBox.Show("Xóa tài liệu thành công.", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Information);
                await ShowDocumentsAsync();
                await ShowDashboardAsync();
            }
            else
            {
                MessageBox.Show("Bạn không có quyền xóa tài liệu này hoặc tài liệu không tồn tại.", "StudyShare", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }

        DragMove();
    }

    private void Minimize_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void Maximize_Click(object sender, RoutedEventArgs e)
    {
        ToggleMaximize();
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }
}
